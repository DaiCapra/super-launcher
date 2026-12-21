using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Super.Launcher;

// A curve drawn over time: the curve itself, the one it replaced (faint), a preset being tried (dashed) and a dot
// that plays along it. Small, it's only the curve.
internal sealed class CurveGraph : Control
{
    private static readonly IBrush LineBrush = global::Super.Launcher.Theme.Frozen(Color.FromRgb(0x8D, 0xB4, 0xEA));
    private static readonly IBrush PreviewBrush = global::Super.Launcher.Theme.Frozen(Color.FromRgb(0xE0, 0xB0, 0x50));

    private readonly IBrush _background;
    private readonly IBrush _secondary;
    private readonly Typeface _typeface;
    private readonly Pen _gridPen;
    private readonly Pen _beforePen;
    private readonly Pen _shapePen;
    private readonly Pen _previewPen;
    private readonly bool _small;
    private CurveShape? _shape;
    private CurveShape? _before;
    private CurveShape? _preview;
    private double _dot = double.NaN;

    public CurveGraph(Control resources, bool small)
    {
        _small = small;
        _background = resources.ThemeBrush(small ? "TrackBrush" : "PanelBrush");
        _secondary = resources.ThemeBrush("SecondaryTextBrush");
        _typeface = new Typeface(resources.ThemeFont("UiFont"));
        _gridPen = new Pen(resources.ThemeBrush("PanelBorderBrush"), 1);
        _beforePen = new Pen(_secondary, 1, new DashStyle([3, 3], 0));
        _shapePen = new Pen(small ? resources.ThemeBrush("TextBrush") : LineBrush, small ? 1.25 : 2, lineJoin: PenLineJoin.Round);
        _previewPen = new Pen(PreviewBrush, 1.5, new DashStyle([4, 3], 0), lineJoin: PenLineJoin.Round);
    }

    public CurveShape? Shape
    {
        get => _shape;
        set => Change(ref _shape, value);
    }

    // The curve as it was before any edit, drawn faintly behind when it differs.
    public CurveShape? Before
    {
        get => _before;
        set => Change(ref _before, value);
    }

    public CurveShape? Preview
    {
        get => _preview;
        set => Change(ref _preview, value);
    }

    // How far the dot is along the time shown, 0 to 1. NaN hides it.
    public double Dot
    {
        get => _dot;
        set
        {
            if (!value.Equals(_dot))
            {
                _dot = value;
                InvalidateVisual();
            }
        }
    }

    // Around the plot; the big graph also keeps room on the left for the value labels.
    private double Pad => _small ? 5 : 18;

    private double Axis => _small ? 0 : 14;

    // The big graph keeps a strip on the right for the value alone, as easings.net shows it.
    private double Strip => _small ? 0 : 36;

    public override void Render(DrawingContext drawing)
    {
        double width = Bounds.Width;
        double height = Bounds.Height;
        drawing.DrawRectangle(_background, null, new RoundedRect(new Rect(0, 0, width, height), 4));
        CurveShape[] shapes = [.. new[] { _before, _preview, _shape }.OfType<CurveShape>()];
        if (shapes.Length == 0 || width < 8 || height < 8)
        {
            return;
        }

        var plot = Fit(shapes, width, height);
        if (!_small)
        {
            DrawGrid(drawing, plot);
        }

        foreach (var (shape, pen) in new[] { (_before, _beforePen), (_shape, _shapePen), (_preview, _previewPen) })
        {
            if (shape is not null)
            {
                DrawCurve(drawing, plot, shape, pen);
            }
        }

        if (!double.IsNaN(_dot) && (_preview ?? _shape) is { } played)
        {
            DrawDot(drawing, plot, played, _preview is null ? LineBrush : PreviewBrush);
        }
    }

    // Time 0 to 1 at least, and value 0 to 1 at least, widened to hold every curve shown.
    private Plot Fit(CurveShape[] shapes, double width, double height)
    {
        double from = Math.Min(0, shapes.Min(shape => shape.Start));
        double to = Math.Max(1, shapes.Max(shape => shape.End));
        var area = new Rect(Pad + Axis, Pad, Math.Max(1, width - 2 * Pad - Strip - Axis), Math.Max(1, height - 2 * Pad));
        var plot = new Plot(area, from, to, 0, 1, _small ? 48 : 240);
        double[] values = [.. shapes.SelectMany(shape => plot.Times.Select(shape.Evaluate))];
        return plot with { Low = Math.Min(0, values.Min()), High = Math.Max(1, values.Max()) };
    }

    // Lines at values 0 and 1, labelled, and at times 0 and 1.
    private void DrawGrid(DrawingContext drawing, Plot plot)
    {
        foreach (double value in new[] { 0.0, 1.0 })
        {
            drawing.DrawLine(_gridPen, plot.At(plot.From, value), plot.At(plot.To, value));
            Label(drawing, value.ToString("0"), new Point(plot.Area.Left - 12, plot.At(plot.From, value).Y - 7));
        }

        foreach (double time in new[] { 0.0, 1.0 })
        {
            double x = plot.At(time, 0).X;
            drawing.DrawLine(_gridPen, new Point(x, plot.Area.Top), new Point(x, plot.Area.Bottom));
        }
    }

    private static void DrawCurve(DrawingContext drawing, Plot plot, CurveShape shape, Pen pen)
    {
        Point[] points = [.. plot.Times.Select(time => plot.At(time, shape.Evaluate(time)))];
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], false);
            foreach (var point in points.Skip(1))
            {
                context.LineTo(point);
            }

            context.EndFigure(false);
        }

        drawing.DrawGeometry(null, pen, geometry);
    }

    // The dot on the curve, and on the big graph the same value alone in the strip.
    private void DrawDot(DrawingContext drawing, Plot plot, CurveShape played, IBrush brush)
    {
        double time = plot.From + (plot.To - plot.From) * Math.Clamp(_dot, 0, 1);
        var point = plot.At(time, played.Evaluate(time));
        drawing.DrawEllipse(brush, null, point, 4.5, 4.5);
        if (Strip > 0)
        {
            double x = plot.Area.Right + Strip / 2 + Pad / 2;
            drawing.DrawLine(_gridPen, new Point(x, plot.Area.Top), new Point(x, plot.Area.Bottom));
            drawing.DrawEllipse(brush, null, new Point(x, point.Y), 6, 6);
        }
    }

    private void Label(DrawingContext drawing, string text, Point at)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, _typeface, 11, _secondary);
        drawing.DrawText(formatted, at);
    }

    private void Change(ref CurveShape? field, CurveShape? value)
    {
        if (!ReferenceEquals(field, value))
        {
            field = value;
            InvalidateVisual();
        }
    }

    // The area the curves are drawn in, the times and values it spans, and how many steps a curve is drawn in.
    private sealed record Plot(Rect Area, double From, double To, double Low, double High, int Samples)
    {
        public IEnumerable<double> Times => Enumerable.Range(0, Samples + 1).Select(i => From + (To - From) * i / Samples);

        public Point At(double time, double value) => new(
            Area.Left + (time - From) / (To - From) * Area.Width,
            Area.Bottom - (value - Low) / (High - Low) * Area.Height);
    }
}
