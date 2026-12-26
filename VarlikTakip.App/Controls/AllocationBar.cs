using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.App.ViewModels;

namespace VarlikTakip.App.Controls;

/// <summary>
/// Varlık türlerinin toplam içindeki payını tek yatay çubukta gösterir.
/// </summary>
public sealed class AllocationBar : FrameworkElement
{
    private const double Gap = 2;

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.Register(
        nameof(Items), typeof(IReadOnlyList<KindRow>), typeof(AllocationBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<KindRow>? Items { get => (IReadOnlyList<KindRow>?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var x = e.GetPosition(this).X;
        var text = Segments().Where(s => x >= s.X && x <= s.X + s.Width).Select(s => $"{s.Row.Name}: {s.Row.ValueText} ({s.Row.ShareText})").FirstOrDefault();
        if (text is not null && !Equals(ToolTip, text))
            ToolTip = text;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), ActualHeight / 2, ActualHeight / 2));
        foreach (var (row, x, width) in Segments())
            dc.DrawRectangle(row.Brush, null, new Rect(x, 0, width, ActualHeight));
        dc.Pop();
    }

    private IEnumerable<(KindRow Row, double X, double Width)> Segments()
    {
        var rows = (Items ?? []).Where(r => r.Value > 0).ToList();
        var total = (double)rows.Sum(r => r.Value);
        if (total <= 0)
            yield break;

        var room = Math.Max(ActualWidth - Gap * (rows.Count - 1), 0);
        double x = 0;
        foreach (var row in rows)
        {
            var width = room * (double)row.Value / total;
            yield return (row, x, width);
            x += width + Gap;
        }
    }
}
