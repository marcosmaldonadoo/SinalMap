namespace SinalMap.Domain;

public enum WifiBand { Unknown, Ghz24, Ghz5 }

/// <summary>Anúncio BSS em cache; não representa ocupação do canal nem uma nova leitura da conexão.</summary>
public sealed record NearbyWifiNetwork(string? Ssid, string SsidHex, string Bssid, int? RssiDbm,
    uint? FrequencyKHz, int? Channel, WifiBand Band, int? WidthMhz, uint? OccupiedCenterKHz,
    ulong HostTimestamp, bool InRegDomain, IReadOnlyList<ProbeIssue> Issues);

public sealed record NearbyWifiSnapshot(Guid InterfaceId, DateTimeOffset QueriedAt,
    IReadOnlyList<NearbyWifiNetwork> Networks, IReadOnlyList<ProbeIssue> Issues);
