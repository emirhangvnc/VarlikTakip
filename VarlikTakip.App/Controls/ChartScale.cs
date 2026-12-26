using System.Globalization;
using System.Windows;
using System.Windows.Media;
using VarlikTakip.Service.Common;

namespace VarlikTakip.App.Controls;

/// <summary>
/// Grafiklerin ortak eksen hesapları ve yazı çizimi.
/// </summary>
internal static class ChartScale
{
    private static readonly Typeface Face = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface BoldFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    /// <summary>
    /// Aralığı yaklaşık <paramref name="count"/> parçaya bölen yuvarlak adım (1, 2, 2,5 veya 5'in katı).
    /// </summary>
    public static double NiceStep(double range, int count)
    {
        if (range <= 0)
            return 1;

        var raw = range / count;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var part = raw / magnitude;
        return magnitude * (part <= 1 ? 1 : part <= 2 ? 2 : part <= 2.5 ? 2.5 : part <= 5 ? 5 : 10);
    }

    /// <summary>
    /// Eksen değerini kısa yazar (1,04 Mn, 250 B); basamak sayısı adıma göre seçilir.
    /// </summary>
    public static string Axis(double value, double step)
    {
        var (unit, suffix) = Math.Abs(value) >= 1_000_000 ? (1_000_000d, " Mn") : Math.Abs(value) >= 1_000 ? (1_000d, " B") : (1d, string.Empty);
        var digits = 0;
        while (digits < 3 && Math.Abs(step / unit * Math.Pow(10, digits) % 1) > 1e-6)
            digits++;
        return (value / unit).ToString("N" + digits, DisplayNames.Culture) + suffix;
    }

    public static FormattedText Text(Visual owner, string text, double size, Brush brush, bool bold = false)
        => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, bold ? BoldFace : Face, size, brush,
            VisualTreeHelper.GetDpi(owner).PixelsPerDip);
}
