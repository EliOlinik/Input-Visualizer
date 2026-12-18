using System.Globalization;
using System.Windows;
using System.Windows.Media;
using InputVisualizer.Core.State;

namespace InputVisualizer.App.Controls;

/// <summary>
/// Running graph of one axis: the newest value at the right edge, older values scrolling left. Draws held
/// values as steps (devices report discrete samples) and each time bucket as a vertical min..max stroke, so a
/// flick faster than one pixel still shows its full travel.
/// </summary>
public sealed class AxisGraph : FrameworkElement
{
    public static readonly DependencyProperty HistoryProperty = DependencyProperty.Register(
        nameof(History), typeof(AxisHistory), typeof(AxisGraph),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Time at the right edge. Updated once per frame; frozen while paused.</summary>
    public static readonly DependencyProperty NowMsProperty = DependencyProperty.Register(
        nameof(NowMs), typeof(long), typeof(AxisGraph),
        new FrameworkPropertyMetadata(0L, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty WindowSecondsProperty = DependencyProperty.Register(
        nameof(WindowSeconds), typeof(double), typeof(AxisGraph),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TraceBrushProperty = DependencyProperty.Register(
        nameof(TraceBrush), typeof(Brush), typeof(AxisGraph),
        new FrameworkPropertyMetadata(Brushes.DeepSkyBlue, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((AxisGraph)d)._tracePen = null));

    private static readonly Brush BackgroundBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x1E, 0x22, 0x28)));
    private static readonly Pen CentrePen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x5A, 0x63, 0x70))), 1) { DashStyle = DashStyles.Dash });
    private static readonly Pen GridPen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(0x33, 0x39, 0x42))), 1));
    private static readonly Brush LabelBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x7F, 0x8A, 0x99)));
    private static readonly Typeface LabelFace = new("Segoe UI");

    private HistoryPoint[] _points = new HistoryPoint[1024];
    private Pen? _tracePen;

    public AxisHistory? History
    {
        get => (AxisHistory?)GetValue(HistoryProperty);
        set => SetValue(HistoryProperty, value);
    }

    public long NowMs
    {
        get => (long)GetValue(NowMsProperty);
        set => SetValue(NowMsProperty, value);
    }

    public double WindowSeconds
    {
        get => (double)GetValue(WindowSecondsProperty);
        set => SetValue(WindowSecondsProperty, value);
    }

    public Brush TraceBrush
    {
        get => (Brush)GetValue(TraceBrushProperty);
        set => SetValue(TraceBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width < 2 || height < 2)
            return;

        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, width, height));
        // Plot inside a small margin so a full-scale value is not hidden under the border.
        const double Pad = 3;
        double plotHeight = height - 2 * Pad;
        double Y(float position) => Pad + (1 - position) * plotHeight;

        dc.DrawLine(GridPen, new Point(0, Y(0.25f)), new Point(width, Y(0.25f)));
        dc.DrawLine(GridPen, new Point(0, Y(0.75f)), new Point(width, Y(0.75f)));
        dc.DrawLine(CentrePen, new Point(0, Y(0.5f)), new Point(width, Y(0.5f)));
        for (int s = 1; s < WindowSeconds; s++)
        {
            double x = width * s / WindowSeconds;
            dc.DrawLine(GridPen, new Point(x, 0), new Point(x, height));
        }
        DrawLabel(dc, $"-{WindowSeconds:0}s", 4, height - 15);

        var history = History;
        if (history is null)
            return;

        long windowMs = (long)(WindowSeconds * 1000);
        long now = NowMs;
        long from = now - windowMs;
        // Sized from the window, not from Count: the input thread may add buckets between the two calls.
        int needed = (int)(windowMs / history.BucketMs + 2);
        if (_points.Length < needed)
            _points = new HistoryPoint[Math.Max(needed, _points.Length * 2)];

        int count = history.CopyWindow(from, _points, out float? before);
        // While paused the history keeps recording; leave out what arrived after the frozen right edge.
        while (count > 0 && _points[count - 1].TimeMs > now)
            count--;
        if (count == 0 && before is null)
            return;

        double X(long t) => Math.Clamp(width * (t - from) / windowMs, 0, width);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            float level;
            int i = 0;
            if (before is { } held)
            {
                level = held;
                ctx.BeginFigure(new Point(0, Y(level)), false, false);
            }
            else
            {
                var first = _points[0];
                level = first.Last;
                ctx.BeginFigure(new Point(X(first.TimeMs), Y(first.Min)), false, false);
                ctx.LineTo(new Point(X(first.TimeMs), Y(first.Max)), true, false);
                ctx.LineTo(new Point(X(first.TimeMs), Y(first.Last)), true, false);
                i = 1;
            }

            for (; i < count; i++)
            {
                var p = _points[i];
                double x = X(p.TimeMs);
                ctx.LineTo(new Point(x, Y(level)), true, false);       // hold the previous value up to this bucket
                if (p.Min != p.Max)
                {
                    ctx.LineTo(new Point(x, Y(p.Min)), true, false);   // full travel within the bucket
                    ctx.LineTo(new Point(x, Y(p.Max)), true, false);
                }
                ctx.LineTo(new Point(x, Y(p.Last)), true, false);
                level = p.Last;
            }
            ctx.LineTo(new Point(width, Y(level)), true, false);       // held until now
        }
        geometry.Freeze();

        _tracePen ??= Freeze(new Pen(TraceBrush, 1.5) { LineJoin = PenLineJoin.Round });
        dc.DrawGeometry(null, _tracePen, geometry);
    }

    private void DrawLabel(DrawingContext dc, string text, double x, double y)
    {
        var formatted = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, LabelFace, 10,
            LabelBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(formatted, new Point(x, y));
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
