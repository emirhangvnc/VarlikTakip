using System.Windows;

namespace VarlikTakip.App.Controls;

/// <summary>
/// Sol menü satırının sağında görünen küçük sayı.
/// </summary>
public static class Nav
{
    public static readonly DependencyProperty BadgeProperty = DependencyProperty.RegisterAttached(
        "Badge", typeof(string), typeof(Nav), new PropertyMetadata(string.Empty));

    public static string GetBadge(DependencyObject o) => (string)o.GetValue(BadgeProperty);

    public static void SetBadge(DependencyObject o, string value) => o.SetValue(BadgeProperty, value);
}
