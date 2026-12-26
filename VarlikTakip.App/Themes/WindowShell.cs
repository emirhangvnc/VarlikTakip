using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace VarlikTakip.App.Themes;

/// <summary>
/// Pencereyi açılış anından itibaren koyu gösterir: başlık çubuğunu temaya uydurur ve
/// ilk kare çizilene kadar pencereyi gizli tutar, böylece beyaz parlama olmaz (Windows 10 20H1+ / 11).
/// </summary>
public static class WindowShell
{
    private const int DwmwaCloak = 13;
    private const int DwmwaUseImmersiveDarkModeOld = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;

    /// <summary>
    /// Temadaki pencere stili bunu açar; ekrana gelecek her pencereye uygulanır.
    /// </summary>
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(WindowShell), new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEnabled(DependencyObject o) => (bool)o.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject o, bool value) => o.SetValue(IsEnabledProperty, value);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmFlush();

    private static void OnIsEnabledChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not Window window || e.NewValue is not true)
            return;

        window.SourceInitialized += (_, _) => Prepare(window);
        window.ContentRendered += (_, _) => Reveal(window);
    }

    private static void Prepare(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;

        if (window.Background is SolidColorBrush background && HwndSource.FromHwnd(hwnd)?.CompositionTarget is { } target)
            target.BackgroundColor = background.Color;

        if (Set(hwnd, DwmwaUseImmersiveDarkMode, 1) != 0)
            Set(hwnd, DwmwaUseImmersiveDarkModeOld, 1);

        if (window.TryFindResource("Sidebar") is SolidColorBrush caption)
            Set(hwnd, DwmwaCaptionColor, ColorRef(caption.Color));
        if (window.TryFindResource("Border") is SolidColorBrush border)
            Set(hwnd, DwmwaBorderColor, ColorRef(border.Color));

        Set(hwnd, DwmwaCloak, 1);
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => Reveal(window));
    }

    private static void Reveal(Window window)
    {
        DwmFlush();
        Set(new WindowInteropHelper(window).Handle, DwmwaCloak, 0);
    }

    private static int Set(IntPtr hwnd, int attribute, int value) => DwmSetWindowAttribute(hwnd, attribute, ref value, sizeof(int));

    private static int ColorRef(Color c) => c.R | c.G << 8 | c.B << 16;
}
