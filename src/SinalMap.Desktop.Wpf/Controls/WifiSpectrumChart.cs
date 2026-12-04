using System.Globalization;
using System.Windows;
using System.Windows.Media;
using SinalMap.Domain;
using SinalMap.Presentation;

namespace SinalMap.Desktop.Wpf.Controls;

/// <summary>Distribuição dos anúncios BSS. Só desenha largura quando ela foi anunciada e decodificada.</summary>
public sealed class WifiSpectrumChart : FrameworkElement
{
    private readonly List<(Rect Bounds, NearbyNetworkRow Row)> hitRegions = [];
    public static readonly DependencyProperty NetworksProperty = DependencyProperty.Register(nameof(Networks), typeof(IReadOnlyList<NearbyNetworkRow>), typeof(WifiSpectrumChart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty BandProperty = DependencyProperty.Register(nameof(Band), typeof(WifiBand), typeof(WifiSpectrumChart), new FrameworkPropertyMetadata(WifiBand.Ghz24, FrameworkPropertyMetadataOptions.AffectsRender));
    public IReadOnlyList<NearbyNetworkRow>? Networks { get => (IReadOnlyList<NearbyNetworkRow>?)GetValue(NetworksProperty); set => SetValue(NetworksProperty, value); }
    public WifiBand Band { get => (WifiBand)GetValue(BandProperty); set => SetValue(BandProperty, value); }
    public WifiSpectrumChart() { ClipToBounds = true; }

    protected override Size MeasureOverride(Size availableSize) => new(double.IsFinite(availableSize.Width) ? availableSize.Width : 700,
        double.IsFinite(availableSize.Height) ? availableSize.Height : 260);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); hitRegions.Clear();
        if (ActualWidth < 110 || ActualHeight < 110) return;
        dc.DrawRoundedRectangle(Brush("ScopeSurface"), null, new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
        var plot = new Rect(52, 28, ActualWidth - 72, ActualHeight - 66);
        var rows = (Networks ?? []).Where(r => r.Network.RssiDbm.HasValue && r.Network.FrequencyKHz.HasValue && r.Network.Band == Band)
            .OrderByDescending(r => r.IsCurrent).ThenByDescending(r => r.Network.RssiDbm).Take(128).ToArray();
        var minRssi = Math.Min(-100, rows.Length == 0 ? -100 : Math.Floor(rows.Min(r => r.Network.RssiDbm!.Value) / 10d) * 10);
        var maxRssi = Math.Max(-20, rows.Length == 0 ? -20 : Math.Ceiling(rows.Max(r => r.Network.RssiDbm!.Value) / 10d) * 10);
        var minFrequency = Band == WifiBand.Ghz24 ? 2400d : 5150;
        var maxFrequency = Band == WifiBand.Ghz24 ? 2495d : 5900;
        double X(double mhz) => plot.Left + (mhz - minFrequency) / (maxFrequency - minFrequency) * plot.Width;
        double Y(double rssi) => plot.Bottom - (rssi - minRssi) / (maxRssi - minRssi) * plot.Height;
        for (var tick = 0; tick <= 4; tick++)
        {
            var value = minRssi + (maxRssi - minRssi) * tick / 4;
            var y = Y(value); dc.DrawLine(new Pen(Brush("ScopeGrid"), 1), new(plot.Left, y), new(plot.Right, y));
            Text(dc, value.ToString("0", CultureInfo.InvariantCulture), new(10, y - 7), Brush("ScopeText"), 11);
        }
        Text(dc, "RSSI (dBm)", new(14, 8), Brush("ScopeText"), 11);
        var channels = Band == WifiBand.Ghz24 ? Enumerable.Range(1, 14).ToArray() :
            new[] { 36, 40, 44, 48, 52, 56, 60, 64, 100, 104, 108, 112, 116, 120, 124, 128, 132, 136, 140, 144, 149, 153, 157, 161, 165, 169, 173, 177 };
        var lastLabel = double.NegativeInfinity;
        foreach (var channel in channels)
        {
            var mhz = Band == WifiBand.Ghz24 ? channel == 14 ? 2484 : 2407 + channel * 5 : 5000 + channel * 5;
            var x = X(mhz); dc.DrawLine(new Pen(Brush("ScopeGrid"), 1), new(x, plot.Bottom), new(x, plot.Bottom + 5));
            if (x - lastLabel < 25) continue;
            Text(dc, channel.ToString(CultureInfo.InvariantCulture), new(x - 7, plot.Bottom + 10), Brush("ScopeText"), 11); lastLabel = x;
        }
        Text(dc, "Canal", new(plot.Right - 35, ActualHeight - 16), Brush("ScopeText"), 10);
        dc.PushClip(new RectangleGeometry(plot));
        var peaks = new List<(NearbyNetworkRow Row, Point Peak, Brush Color)>();
        foreach (var row in rows.OrderBy(r => r.IsCurrent).ThenBy(r => r.Network.RssiDbm))
        {
            var network = row.Network;
            var peak = new Point(X(network.FrequencyKHz!.Value / 1000d), Y(network.RssiDbm!.Value));
            var color = RowBrush(row); var pen = new Pen(color, row.IsCurrent ? 2.5 : 1.5);
            if (!row.IsRecent) pen.DashStyle = DashStyles.Dash;
            Rect region;
            if (network.WidthMhz is { } width && network.OccupiedCenterKHz is { } center)
            {
                var left = X(center / 1000d - width / 2d); var right = X(center / 1000d + width / 2d);
                var shoulder = (right - left) * .12;
                var geometry = new StreamGeometry();
                using (var context = geometry.Open())
                {
                    context.BeginFigure(new(left, plot.Bottom), true, true);
                    context.LineTo(new(left + shoulder, peak.Y), true, false);
                    context.LineTo(new(right - shoulder, peak.Y), true, false);
                    context.LineTo(new(right, plot.Bottom), true, false);
                }
                var fill = color.Clone(); fill.Opacity = row.IsCurrent ? .2 : .09;
                dc.DrawGeometry(fill, pen, geometry);
                region = new(left, peak.Y, Math.Max(8, right - left), Math.Max(8, plot.Bottom - peak.Y));
            }
            else
            {
                dc.DrawLine(pen, new(peak.X, plot.Bottom), peak);
                dc.DrawEllipse(color, null, peak, 3, 3);
                region = new(peak.X - 6, peak.Y - 4, 12, Math.Max(8, plot.Bottom - peak.Y + 4));
            }
            hitRegions.Add((region, row)); peaks.Add((row, peak, color));
        }
        var labels = new List<Rect>();
        foreach (var item in peaks.OrderByDescending(p => p.Row.IsCurrent).ThenByDescending(p => p.Row.Network.RssiDbm))
        {
            var label = Format(item.Row.DisplayName, item.Color, 11); label.MaxTextWidth = Math.Min(150, plot.Width - 8); label.Trimming = TextTrimming.CharacterEllipsis; label.MaxLineCount = 1;
            var width = Math.Min(150, label.WidthIncludingTrailingWhitespace + 8);
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var bounds = new Rect(Math.Clamp(item.Peak.X - width / 2, plot.Left, plot.Right - width),
                    Math.Clamp(item.Peak.Y - 18 - attempt * 17, plot.Top, plot.Bottom - 17), width, 16);
                if (labels.Any(previous => previous.IntersectsWith(bounds))) continue;
                dc.DrawRoundedRectangle(Brush("ScopeSurface"), null, bounds, 3, 3);
                dc.DrawText(label, new(bounds.Left + 4, bounds.Top));
                labels.Add(bounds); hitRegions.Add((bounds, item.Row)); break;
            }
        }
        dc.Pop();
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var point = e.GetPosition(this);
        ToolTip = hitRegions.LastOrDefault(region => region.Bounds.Contains(point)).Row?.Detail;
    }
    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { base.OnMouseLeave(e); ToolTip = null; }
    private Brush RowBrush(NearbyNetworkRow row)
    {
        if (!row.IsRecent) return Brush("ScopeGuide");
        if (row.IsCurrent) return Brush("ScopeTrace");
        var palette = new[] { "SignalStrong", "SignalGood", "SignalModerate", "SignalWeak", "SpectrumPurple", "SpectrumPink" };
        var hash = row.Network.Bssid.Aggregate(0u, (value, character) => unchecked(value * 31 + character));
        return Brush(palette[hash % (uint)palette.Length]);
    }
    private Brush Brush(string key) => (Brush)FindResource(key);
    private FormattedText Format(string value, Brush brush, double size) => new(value, CultureInfo.GetCultureInfo("pt-BR"), FlowDirection.LeftToRight,
        new Typeface((FontFamily)FindResource("InterfaceFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    private void Text(DrawingContext dc, string value, Point point, Brush brush, double size) => dc.DrawText(Format(value, brush, size), point);
}
