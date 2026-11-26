using System.Globalization;
using System.Windows;
using System.Windows.Media;
using GlucoseTaskbarWidget.Models;
using Brush = System.Windows.Media.Brush;

namespace GlucoseTaskbarWidget.Windows;

public sealed class Sparkline : FrameworkElement
{
    public IReadOnlyList<GlucoseReading> Readings { get; set; } = Array.Empty<GlucoseReading>();
    public Brush LineBrush { get; set; } = Brushes.LightSkyBlue;
    public Brush OutOfRangeBrush { get; set; } = Brushes.IndianRed;
    public GlucoseUnit Unit { get; private set; } = GlucoseUnit.MmolL;
    public double TargetLowMmolL { get; private set; } = AppSettings.DefaultTargetLowMmolL;
    public double TargetHighMmolL { get; private set; } = AppSettings.DefaultTargetHighMmolL;
    public bool ShowAxes { get; set; }

    // Sources are not required to return readings in chronological order. The
    // newest timestamp is the anchor so compact and expanded views always show
    // a recent trailing window, even when the provider prepends or reorders data.
    public static IReadOnlyList<GlucoseReading> FilterByTime(
        IReadOnlyList<GlucoseReading> readings,
        TimeSpan? range)
    {
        var ordered = (readings ?? Array.Empty<GlucoseReading>())
            .Where(r => r.TimestampUtc != default && double.IsFinite(r.ValueMgDl))
            .OrderBy(r => r.TimestampUtc)
            .ToArray();
        if (ordered.Length == 0 || range is null) return ordered;

        var duration = range.Value < TimeSpan.Zero ? TimeSpan.Zero : range.Value;
        var newest = ordered[^1].TimestampUtc;
        var cutoff = newest - duration;
        return ordered.Where(r => r.TimestampUtc >= cutoff && r.TimestampUtc <= newest).ToArray();
    }

    public void Update(
        IReadOnlyList<GlucoseReading> readings,
        GlucoseUnit unit,
        double targetLowMmolL,
        double targetHighMmolL,
        Brush? lineBrush = null)
    {
        Readings = readings;
        Unit = unit;
        TargetLowMmolL = double.IsFinite(targetLowMmolL) ? targetLowMmolL : AppSettings.DefaultTargetLowMmolL;
        TargetHighMmolL = double.IsFinite(targetHighMmolL) ? targetHighMmolL : AppSettings.DefaultTargetHighMmolL;
        if (TargetLowMmolL >= TargetHighMmolL)
        {
            TargetLowMmolL = AppSettings.DefaultTargetLowMmolL;
            TargetHighMmolL = AppSettings.DefaultTargetHighMmolL;
        }
        if (lineBrush is not null) LineBrush = lineBrush;
        InvalidateVisual();
    }

    // Retain the compact widget's original update shape for callers that do not
    // need to change graph settings on every refresh.
    public void Update(IReadOnlyList<GlucoseReading> readings, Brush? lineBrush = null) =>
        Update(readings, Unit, TargetLowMmolL, TargetHighMmolL, lineBrush);

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        if (ActualWidth < 4 || ActualHeight < 4) return;

        var ordered = Readings
            .Where(r => double.IsFinite(r.ValueMgDl))
            .OrderBy(r => r.TimestampUtc)
            .ToArray();
        if (ordered.Length == 0) return;

        var left = ShowAxes ? (Unit == GlucoseUnit.MmolL ? 34.0 : 43.0) : 0.0;
        var right = Math.Max(left + 4, ActualWidth - (ShowAxes ? 5.0 : 0.0));
        var top = ShowAxes ? 3.0 : 0.0;
        var bottom = Math.Max(top + 4, ActualHeight - (ShowAxes ? 19.0 : 0.0));
        var width = Math.Max(4.0, right - left);
        var height = Math.Max(4.0, bottom - top);

        var values = ordered.Select(r => r.ValueFor(Unit)).ToArray();
        var targetLow = TargetLowMmolL * (Unit == GlucoseUnit.MmolL ? 1.0 : 18.0);
        var targetHigh = TargetHighMmolL * (Unit == GlucoseUnit.MmolL ? 1.0 : 18.0);
        var rangeMin = Math.Min(values.Min(), targetLow);
        var rangeMax = Math.Max(values.Max(), targetHigh);
        var range = Math.Max(0.1, rangeMax - rangeMin);
        var padding = Math.Max(range * 0.08, Unit == GlucoseUnit.MmolL ? 0.25 : 5.0);
        var chartMin = Math.Max(0, rangeMin - padding);
        var chartMax = rangeMax + padding;
        if (chartMax - chartMin < (Unit == GlucoseUnit.MmolL ? 1.0 : 18.0))
        {
            var centre = (chartMin + chartMax) / 2;
            var half = Unit == GlucoseUnit.MmolL ? 0.5 : 9.0;
            chartMin = Math.Max(0, centre - half);
            chartMax = centre + half;
        }

        double X(int index) => left + (ordered.Length == 1 ? width : index * width / (ordered.Length - 1));
        double Y(double value) => bottom - ((value - chartMin) / (chartMax - chartMin) * height);
        bool Outside(double value) => value < targetLow || value > targetHigh;

        if (ShowAxes)
        {
            var targetTop = Y(targetHigh);
            var targetBottom = Y(targetLow);
            var bandTop = Math.Max(top, Math.Min(bottom, targetTop));
            var bandBottom = Math.Max(top, Math.Min(bottom, targetBottom));
            if (bandBottom > bandTop)
            {
                var band = new SolidColorBrush(Color.FromArgb(35, 90, 205, 125));
                band.Freeze();
                drawingContext.DrawRectangle(band, null, new Rect(left, bandTop, width, bandBottom - bandTop));
            }

            var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(55, 170, 185, 205)), 0.6);
            drawingContext.DrawLine(gridPen, new Point(left, top), new Point(left, bottom));
            drawingContext.DrawLine(gridPen, new Point(left, bottom), new Point(right, bottom));
            DrawText(drawingContext, FormatAxisValue(chartMax), 0, top - 2, 10, TextAlignment.Left);
            DrawText(drawingContext, FormatAxisValue((chartMin + chartMax) / 2), 0, (top + bottom) / 2 - 6, 10, TextAlignment.Left);
            DrawText(drawingContext, FormatAxisValue(chartMin), 0, bottom - 6, 10, TextAlignment.Left);

            if (ordered.Length == 1)
            {
                DrawText(drawingContext, FormatTime(ordered[0].TimestampUtc), left + width / 2, bottom + 3, 10, TextAlignment.Center);
            }
            else
            {
                DrawText(drawingContext, FormatTime(ordered[0].TimestampUtc), left, bottom + 3, 10, TextAlignment.Left);
                DrawText(drawingContext, FormatTime(ordered[^1].TimestampUtc), right, bottom + 3, 10, TextAlignment.Right);
                if (ordered.Length > 2 && width > 150)
                    DrawText(drawingContext, FormatTime(ordered[ordered.Length / 2].TimestampUtc), left + width / 2, bottom + 3, 10, TextAlignment.Center);
            }
        }

        for (var i = 1; i < ordered.Length; i++)
        {
            var first = values[i - 1];
            var second = values[i];
            // A segment is unsafe if either endpoint is outside the configured range.
            var brush = Outside(first) || Outside(second) ? OutOfRangeBrush : LineBrush;
            var pen = new Pen(brush, ShowAxes ? 1.8 : (ActualWidth < 100 ? 1.2 : 2.0))
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            drawingContext.DrawLine(pen, new Point(X(i - 1), Y(first)), new Point(X(i), Y(second)));
        }

        var latest = values[^1];
        var latestBrush = Outside(latest) ? OutOfRangeBrush : LineBrush;
        drawingContext.DrawEllipse(latestBrush, null, new Point(X(values.Length - 1), Y(latest)), ShowAxes ? 3.0 : 2.2, ShowAxes ? 3.0 : 2.2);
    }

    private string FormatAxisValue(double value) => GlucoseFormat.DisplayNumber(value, Unit);

    private static string FormatTime(DateTimeOffset timestampUtc) =>
        timestampUtc.ToLocalTime().ToString("HH:mm", CultureInfo.CurrentCulture);

    private void DrawText(DrawingContext context, string text, double anchorX, double y, double fontSize, TextAlignment alignment)
    {
        var dpi = IsInitialized ? VisualTreeHelper.GetDpi(this).PixelsPerDip : 1.0;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),
            fontSize,
            new SolidColorBrush(Color.FromRgb(190, 202, 216)),
            dpi)
        { TextAlignment = alignment };
        var x = alignment switch
        {
            TextAlignment.Right => anchorX - formatted.Width,
            TextAlignment.Center => anchorX - formatted.Width / 2,
            _ => anchorX
        };
        context.DrawText(formatted, new Point(x, y));
    }
}
