using System.IO;
using System.Windows;
using SinalMap.Application;
using SinalMap.Infrastructure.Windows;
using SinalMap.Infrastructure.Windows.Native;
using SinalMap.Presentation;
using SinalMap.Desktop.Wpf.Services;

namespace SinalMap.Desktop.Wpf;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--software-rendering", StringComparer.Ordinal))
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        base.OnStartup(e);
        var window = new MainWindow();
        var clock = new SystemProbeClock();
        var reader = new JsonSessionReader();
        var wifi = new WindowsWifiMonitor(clock, preferRealtimeRssi: true);
        var speedHistory = new JsonSpeedTestReader();
        var viewModel = new ProbeViewModel(wifi, new WindowsIcmpProbe(clock), clock,
            new JsonSessionStore(), reader.ReadAsync, new ProbeDialogs(window),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SinalMap", "results"),
            ex => ex is NativeWifiException native
                ? $"{native.Issue.Operation}: falha na API Wi-Fi (código {native.Issue.NativeCode?.ToString() ?? "n/a"}). Confira WlanSvc e o consentimento de localização no Windows; executar como administrador não substitui consentimento."
                : "A operação falhou. Confira a interface Wi-Fi e tente novamente.",
            signalRefresher: new WindowsWifiSignalRefresher(clock), nearbyReader: new WindowsNearbyWifiReader(clock),
            allowLegacyCollection: false, readSpeedHistory: speedHistory.TryReadAsync);
        window.DataContext = viewModel;
        window.FloorPlan = new FloorPlanViewModel(viewModel, new JsonFloorPlanProjectStore(),
            new FloorPlanDialogs(() => window.ActiveFloorPlanWindow ?? window), new FloorPlanImageLoader());
        MainWindow = window;
        window.Show();
    }
}
