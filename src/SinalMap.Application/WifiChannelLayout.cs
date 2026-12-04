using SinalMap.Domain;

namespace SinalMap.Application;

/// <summary>Numeração calculada da frequência BSS e largura anunciada em IEs HT/VHT suportados.</summary>
public static class WifiChannelLayout
{
    public static (WifiBand Band, int? Channel) FromFrequency(uint? khz) => khz switch
    {
        >= 2412000 and <= 2472000 when (khz.Value - 2407000) % 5000 == 0 => (WifiBand.Ghz24, (int)((khz.Value - 2407000) / 5000)),
        2484000 => (WifiBand.Ghz24, 14),
        >= 5180000 and <= 5885000 when (khz.Value - 5000000) % 5000 == 0 => (WifiBand.Ghz5, (int)((khz.Value - 5000000) / 5000)),
        _ => (WifiBand.Unknown, null)
    };

    public static (int? WidthMhz, uint? CenterKHz, string? Reason) ReadWidth(uint? frequency, ReadOnlySpan<byte> ies)
    {
        var (band, channel) = FromFrequency(frequency);
        if (channel is null) return (null, null, "Frequência fora das bandas suportadas.");
        int? width = null; uint? center = null;
        byte[]? ht = null; byte[]? vht = null;
        for (var offset = 0; offset < ies.Length;)
        {
            if (ies.Length - offset < 2 || ies[offset + 1] > ies.Length - offset - 2)
                return (null, null, "Elemento de informação truncado.");
            var id = ies[offset]; var data = ies.Slice(offset + 2, ies[offset + 1]);
            if (id == 61)
            {
                if (ht is not null || data.Length < 22) return (null, null, "Anúncio HT ausente de campos ou duplicado.");
                ht = data.ToArray();
            }
            if (id == 192)
            {
                if (vht is not null || data.Length < 5) return (null, null, "Anúncio VHT ausente de campos ou duplicado.");
                vht = data.ToArray();
            }
            offset += 2 + data.Length;
        }
        if (ht is not null)
        {
            if (ht[0] != channel) return (null, null, "O canal HT difere da frequência BSS; largura descartada.");
            var secondary = ht[1] & 3;
            if ((ht[1] & 4) == 0 && secondary == 0) { width = 20; center = frequency; }
            else if ((ht[1] & 4) != 0 && secondary is 1 or 3)
            { width = 40; center = (uint)(frequency!.Value + (secondary == 1 ? 10000 : -10000)); }
            else return (null, null, "Combinação HT de largura/canal secundário não suportada.");
        }
        if (vht is not null && vht[0] != 0)
        {
            // 80+80 e extensões HE/EHT não são reduzidos a uma faixa contígua presumida.
            if (band != WifiBand.Ghz5 || vht[1] == 0)
                return (null, null, "Largura VHT não contígua ou não suportada.");
            var firstCenter = (uint)(5000000 + vht[1] * 5000);
            if (vht[0] == 1 && vht[2] == 0) { width = 80; center = firstCenter; }
            else if (vht[0] == 1 && Math.Abs(vht[1] - vht[2]) == 8)
            {
                if (Math.Abs((long)frequency!.Value - firstCenter) is not (10000 or 30000))
                    return (null, null, "O canal primário não pertence ao segmento VHT de 80 MHz anunciado.");
                width = 160; center = (uint)(5000000 + vht[2] * 5000);
            }
            else if (vht[0] == 2 && vht[2] == 0) { width = 160; center = firstCenter; }
            else return (null, null, "Largura VHT não contígua ou não suportada.");
        }
        if (width is null || center is null) return (null, null, "Largura não anunciada nos elementos HT/VHT suportados.");
        var distance = Math.Abs((long)frequency!.Value - center.Value);
        var aligned = width.Value switch { 20 => distance == 0, 40 => distance == 10000,
            80 => distance is 10000 or 30000, 160 => distance is 10000 or 30000 or 50000 or 70000, _ => false };
        if (!aligned ||
            (band == WifiBand.Ghz24 && (center - width * 500L < 2400000 || center + width * 500L > 2483500)) ||
            (band == WifiBand.Ghz5 && (center - width * 500L < 5150000 || center + width * 500L > 5895000)))
            return (null, null, "Centro/largura anunciados incompatíveis com a frequência BSS.");
        return (width, center, null);
    }
}
