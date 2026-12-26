using System.Windows;
using System.Windows.Input;

namespace VarlikTakip.App.Controls;

/// <summary>
/// Kaydırılan sayfanın içindeki tablo fare tekerleğini yutmasın, sayfa kaysın.
/// </summary>
public static class WheelPassthrough
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(WheelPassthrough), new PropertyMetadata(false, OnChanged));

    public static bool GetIsEnabled(DependencyObject o) => (bool)o.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject o, bool value) => o.SetValue(IsEnabledProperty, value);

    private static void OnChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not UIElement element)
            return;

        element.PreviewMouseWheel -= Forward;
        if (e.NewValue is true)
            element.PreviewMouseWheel += Forward;
    }

    private static void Forward(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not FrameworkElement { Parent: UIElement parent })
            return;

        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = sender });
    }
}
