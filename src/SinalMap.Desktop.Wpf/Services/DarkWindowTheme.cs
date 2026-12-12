using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace SinalMap.Desktop.Wpf.Services;

/// <summary>Aplica as cores somente à moldura das janelas do aplicativo, quando suportadas.</summary>
internal static class DarkWindowTheme
{
    public static void Attach(Window window) => window.SourceInitialized += (_, _) =>
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) return;
        var handle = new WindowInteropHelper(window).Handle;
        Set(handle, 20, 1);
        Set(handle, 35, ColorRef(((SolidColorBrush)window.FindResource("ShellSurface")).Color));
        Set(handle, 36, ColorRef(((SolidColorBrush)window.FindResource("Ink")).Color));
    };
    private static int ColorRef(Color color) => color.R | color.G << 8 | color.B << 16;
    private static void Set(nint handle, uint attribute, int value)
    {
        var result = DwmSetWindowAttribute(handle, attribute, ref value, sizeof(int));
        if (result < 0) System.Diagnostics.Debug.WriteLine($"DwmSetWindowAttribute({attribute}): 0x{result:X8}");
    }
    [DllImport("dwmapi.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(nint handle, uint attribute, ref int value, int size);
}
