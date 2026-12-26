using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VarlikTakip.Service.Common;
using VarlikTakip.Service.Portfolio;

namespace VarlikTakip.App.Controls;

/// <summary>
/// Toplam varlığın günlük çizgi grafiği. Fareyle üzerine gelince o günün değerini gösterir.
/// </summary>
public sealed class HistoryChart : FrameworkElement
{
    private const double AxisWidth = 62;
    private const double AxisHeight = 24;
    private const double TopSpace = 8;

    public static readonly DependencyProperty PointsProperty = Register(nameof(Points), typeof(IReadOnlyList<NetWorthPoint>));
    public static readonly DependencyProperty LineBrushProperty = Register(nameof(LineBrush), typeof(Brush));
    public static readonly DependencyProperty GridBrushProperty = Register(nameof(GridBrush), typeof(Brush));
    public static readonly DependencyProperty LabelBrushProperty = Register(nameof(LabelBrush), typeof(Brush));
    public static readonly DependencyProperty TooltipBrushProperty = Register(nameof(TooltipBrush), typeof(Brush));
    public static readonly DependencyProperty SurfaceBrushProperty = Register(nameof(SurfaceBrush), typeof(Brush));

    private int _hover = -1;

    public IReadOnlyList<NetWorthPoint>? Points { get => (IReadOnlyList<NetWorthPoint>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    public Brush LineBrush { get => (Brush)GetValue(LineBrushProperty); set => SetValue(LineBrushProperty, value); }

    public Brush GridBrush { get => (Brush)GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }

    public Brush LabelBrush { get => (Brush)GetValue(LabelBrushProperty); set => SetValue(LabelBrushProperty, value); }

    public Brush TooltipBrush { get => (Brush)GetValue(TooltipBrushProperty); set => SetValue(TooltipBrushProperty, value); }

    public Brush SurfaceBrush { get => (Brush)GetValue(SurfaceBrushProperty); set => SetValue(SurfaceBrushProperty, value); }

    private double PlotWidth => Math.Max(ActualWidth - AxisWidth, 1);

    private double PlotHeight => Math.Max(ActualHeight - AxisHeight - TopSpace, 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = IndexAt(e.GetPosition(this).X);
        if (index == _hover)
            return;
        _hover = index;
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

        if (Points is not { Count: > 0 } points || ActualWidth < 120 || ActualHeight < 60)
            return;

        var min = (double)points.Min(p => p.Value);
        var max = (double)points.Max(p => p.Value);
        if (max - min < Math.Max(Math.Abs(max) * 0.002, 1))
        {
            var pad = Math.Max(Math.Abs(max) * 0.01, 1);
            min -= pad;
            max += pad;
        }

        var step = ChartScale.NiceStep(max - min, 3);
        var low = Math.Floor(min / step) * step;
        var high = Math.Ceiling(max / step) * step;

        double X(int i) => points.Count == 1 ? PlotWidth : PlotWidth * (points[i].Date.DayNumber - points[0].Date.DayNumber)
                                                           / (points[^1].Date.DayNumber - points[0].Date.DayNumber);
        double Y(double v) => TopSpace + PlotHeight * (1 - (v - low) / (high - low));

        var grid = new Pen(GridBrush, 1);
        for (var v = low; v <= high + step / 2; v += step)
        {
            var y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(grid, new Point(0, y), new Point(PlotWidth, y));
            var label = ChartScale.Text(this, ChartScale.Axis(v, step), 11, LabelBrush);
            dc.DrawText(label, new Point(PlotWidth + 12, y - label.Height / 2));
        }

        DrawDates(dc, points);

        if (points.Count > 1)
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(new Point(X(0), Y((double)points[0].Value)), false, false);
                for (var i = 1; i < points.Count; i++)
                    g.LineTo(new Point(X(i), Y((double)points[i].Value)), true, true);
            }

            geometry.Freeze();
            dc.DrawGeometry(null, new Pen(LineBrush, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geometry);
        }

        var marked = _hover >= 0 && _hover < points.Count ? _hover : points.Count - 1;
        var dot = new Point(X(marked), Y((double)points[marked].Value));
        if (marked == _hover)
            dc.DrawLine(new Pen(LabelBrush, 1), new Point(Math.Round(dot.X) + 0.5, TopSpace), new Point(Math.Round(dot.X) + 0.5, TopSpace + PlotHeight));
        dc.DrawEllipse(LineBrush, new Pen(SurfaceBrush, 2), dot, 5, 5);

        if (marked == _hover)
            DrawTooltip(dc, points[marked], dot);
    }

    private static DependencyProperty Register(string name, Type type)
        => DependencyProperty.Register(name, type, typeof(HistoryChart),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private int IndexAt(double x)
    {
        if (Points is not { Count: > 0 } points || x > PlotWidth + 8)
            return -1;

        var first = points[0].Date.DayNumber;
        var day = first + x / PlotWidth * (points[^1].Date.DayNumber - first);
        var best = 0;
        for (var i = 1; i < points.Count; i++)
        {
            if (Math.Abs(points[i].Date.DayNumber - day) < Math.Abs(points[best].Date.DayNumber - day))
                best = i;
        }

        return best;
    }

    private void DrawDates(DrawingContext dc, IReadOnlyList<NetWorthPoint> points)
    {
        var first = points[0].Date;
        var last = points[^1].Date;
        var days = last.DayNumber - first.DayNumber;
        if (days == 0)
        {
            var only = ChartScale.Text(this, first.ToString("d MMM", DisplayNames.Culture), 11, LabelBrush);
            dc.DrawText(only, new Point(PlotWidth - only.Width, ActualHeight - only.Height));
            return;
        }

        var room = Math.Max((int)(PlotWidth / 84), 1);
        var dates = new List<DateOnly>();
        string format;

        if (days <= 62)
        {
            var every = new[] { 1, 2, 3, 7, 14, 28 }.First(n => days / n <= room || n == 28);
            for (var d = first; d <= last; d = d.AddDays(every))
                dates.Add(d);
            format = "d MMM";
        }
        else
        {
            var months = days / 30.4;
            var every = new[] { 1, 2, 3, 6, 12, 24 }.First(n => months / n <= room || n == 24);
            for (var d = new DateOnly(first.Year, first.Month, 1).AddMonths(1); d <= last; d = d.AddMonths(1))
            {
                if ((d.Month - 1) % Math.Min(every, 12) == 0 && (every <= 12 || d.Year % 2 == 0))
                    dates.Add(d);
            }

            format = months > 14 ? "MMM yy" : "MMM";
        }

        foreach (var d in dates)
        {
            var x = PlotWidth * (d.DayNumber - first.DayNumber) / days;
            var label = ChartScale.Text(this, d.ToString(format, DisplayNames.Culture), 11, LabelBrush);
            if (x + label.Width <= PlotWidth + 8)
                dc.DrawText(label, new Point(x, ActualHeight - label.Height));
        }
    }

    private void DrawTooltip(DrawingContext dc, NetWorthPoint point, Point dot)
    {
        var value = ChartScale.Text(this, DisplayNames.Money(point.Value), 13, LineBrush, bold: true);
        var date = ChartScale.Text(this, point.Date.ToString("d MMMM yyyy, dddd", DisplayNames.Culture), 11.5, LabelBrush);
        var width = Math.Max(value.Width, date.Width) + 24;
        var height = value.Height + date.Height + 18;
        var x = dot.X + 14 + width > PlotWidth ? dot.X - 14 - width : dot.X + 14;
        var y = Math.Clamp(dot.Y - height / 2, 0, Math.Max(TopSpace + PlotHeight - height, 0));

        dc.DrawRoundedRectangle(TooltipBrush, new Pen(GridBrush, 1), new Rect(Math.Max(x, 0), y, width, height), 6, 6);
        dc.DrawText(value, new Point(Math.Max(x, 0) + 12, y + 8));
        dc.DrawText(date, new Point(Math.Max(x, 0) + 12, y + 10 + value.Height));
    }
}
