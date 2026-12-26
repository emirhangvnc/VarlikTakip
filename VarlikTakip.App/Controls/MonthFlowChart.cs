using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.App.ViewModels;

namespace VarlikTakip.App.Controls;

/// <summary>
/// Son ayların gelir ve giderini yan yana sütunlarla karşılaştırır.
/// </summary>
public sealed class MonthFlowChart : FrameworkElement
{
    private const double AxisWidth = 62;
    private const double AxisHeight = 24;
    private const double TopSpace = 8;

    public static readonly DependencyProperty ItemsProperty = Register(nameof(Items), typeof(IReadOnlyList<TrendRow>));
    public static readonly DependencyProperty IncomeBrushProperty = Register(nameof(IncomeBrush), typeof(Brush));
    public static readonly DependencyProperty ExpenseBrushProperty = Register(nameof(ExpenseBrush), typeof(Brush));
    public static readonly DependencyProperty GridBrushProperty = Register(nameof(GridBrush), typeof(Brush));
    public static readonly DependencyProperty LabelBrushProperty = Register(nameof(LabelBrush), typeof(Brush));
    public static readonly DependencyProperty HoverBrushProperty = Register(nameof(HoverBrush), typeof(Brush));

    private int _hover = -1;

    public IReadOnlyList<TrendRow>? Items { get => (IReadOnlyList<TrendRow>?)GetValue(ItemsProperty); set => SetValue(ItemsProperty, value); }

    public Brush IncomeBrush { get => (Brush)GetValue(IncomeBrushProperty); set => SetValue(IncomeBrushProperty, value); }

    public Brush ExpenseBrush { get => (Brush)GetValue(ExpenseBrushProperty); set => SetValue(ExpenseBrushProperty, value); }

    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    public Brush LabelBrush { get => (Brush)GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    public Brush HoverBrush { get => (Brush)GetValue(HoverBrushProperty); set => SetValue(HoverBrushProperty, value); }

    private double PlotWidth => Math.Max(ActualWidth - AxisWidth, 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var count = Items?.Count ?? 0;
        var x = e.GetPosition(this).X;
        var index = count == 0 || x > PlotWidth ? -1 : Math.Clamp((int)(x / PlotWidth * count), 0, count - 1);
        if (index == _hover)
            return;
        _hover = index;
        ToolTip = index < 0 ? null : Items![index].Tooltip;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        if (Items is not { Count: > 0 } items || ActualHeight < 60)
            return;

        var height = ActualHeight - AxisHeight - TopSpace;
        var max = (double)items.Max(i => Math.Max(i.Income, i.Expense));
        var step = ChartScale.NiceStep(max, 3);
        var high = Math.Max(Math.Ceiling(max / step) * step, step);
        var slot = PlotWidth / items.Count;
        var bar = Math.Min(Math.Max(slot * 0.28, 3), 20);
        var floor = TopSpace + height;

        if (_hover >= 0 && _hover < items.Count)
            dc.DrawRoundedRectangle(HoverBrush, null, new Rect(slot * _hover, 0, slot, floor), 4, 4);

        var grid = new Pen(GridBrush, 1);
        for (var v = 0d; v <= high + step / 2; v += step)
        {
            var y = Math.Round(TopSpace + height * (1 - v / high)) + 0.5;
            dc.DrawLine(grid, new Point(0, y), new Point(PlotWidth, y));
            var label = ChartScale.Text(this, ChartScale.Axis(v, step), 11, LabelBrush);
            dc.DrawText(label, new Point(PlotWidth + 12, y - label.Height / 2));
        }

        for (var i = 0; i < items.Count; i++)
        {
            var center = slot * (i + 0.5);
            Bar(center - bar - 1, items[i].Income, IncomeBrush);
            Bar(center + 1, items[i].Expense, ExpenseBrush);

            var label = ChartScale.Text(this, items[i].Label, 11, LabelBrush);
            if (label.Width < slot || i % 2 == 0)
                dc.DrawText(label, new Point(center - label.Width / 2, ActualHeight - label.Height));
        }

        void Bar(double x, decimal value, Brush brush)
        {
            if (value <= 0)
                return;
            var h = Math.Max(height * (double)value / high, 2);
            var r = Math.Min(3, h);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(x, floor), true, true);
                c.LineTo(new Point(x, floor - h + r), false, false);
                c.ArcTo(new Point(x + r, floor - h), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(x + bar - r, floor - h), false, false);
                c.ArcTo(new Point(x + bar, floor - h + r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
                c.LineTo(new Point(x + bar, floor), false, false);
            }

            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }
    }

    private static DependencyProperty Register(string name, Type type)
        => DependencyProperty.Register(name, type, typeof(MonthFlowChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
}
