using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SdsStudio.Desktop.ViewModels;

namespace SdsStudio.Desktop.Controls;

/// <summary>
/// Custom-drawn scrolling waterfall: the newest FFT line at the top, older lines scrolling down,
/// one bitmap column per FFT bin (240 for the scanner's displayed FFT), stretched to fit. The
/// value range is not in the spec, so colors auto-scale to the min/max of the lines on screen.
/// Band-edge labels (lower / center / upper) are drawn under the plot when the scanner gave them.
/// </summary>
public sealed class WaterfallControl : Control
{
    public static readonly StyledProperty<WaterfallBuffer?> BufferProperty =
        AvaloniaProperty.Register<WaterfallControl, WaterfallBuffer?>(nameof(Buffer));
    public static readonly StyledProperty<string?> LowerLabelProperty =
        AvaloniaProperty.Register<WaterfallControl, string?>(nameof(LowerLabel));
    public static readonly StyledProperty<string?> CenterLabelProperty =
        AvaloniaProperty.Register<WaterfallControl, string?>(nameof(CenterLabel));
    public static readonly StyledProperty<string?> UpperLabelProperty =
        AvaloniaProperty.Register<WaterfallControl, string?>(nameof(UpperLabel));

    /// <summary>Screen pixels per FFT line (taller lines scroll more visibly).</summary>
    public const double RowHeight = 2;
    private const double AxisHeight = 18;
    private const int DefaultBins = 240;

    private static readonly Typeface LabelFace = new(FontFamily.Default);
    private static readonly IBrush Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x10, 0x18));
    private static readonly IBrush AxisBrush = new SolidColorBrush(Color.FromRgb(0x9F, 0xB3, 0xC8));
    private static readonly IPen TickPen = new Pen(new SolidColorBrush(Color.FromRgb(0x4A, 0x5A, 0x6C)), 1);

    private WriteableBitmap? _bitmap;
    private bool _redrawQueued;

    static WaterfallControl()
    {
        AffectsRender<WaterfallControl>(BufferProperty, LowerLabelProperty, CenterLabelProperty, UpperLabelProperty);
        ClipToBoundsProperty.OverrideDefaultValue<WaterfallControl>(true);
    }

    public WaterfallBuffer? Buffer { get => GetValue(BufferProperty); set => SetValue(BufferProperty, value); }
    public string? LowerLabel { get => GetValue(LowerLabelProperty); set => SetValue(LowerLabelProperty, value); }
    public string? CenterLabel { get => GetValue(CenterLabelProperty); set => SetValue(CenterLabelProperty, value); }
    public string? UpperLabel { get => GetValue(UpperLabelProperty); set => SetValue(UpperLabelProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BufferProperty) return;
        if (change.OldValue is WaterfallBuffer old) old.Changed -= OnBufferChanged;
        if (change.NewValue is WaterfallBuffer now) now.Changed += OnBufferChanged;
    }

    private void OnBufferChanged()
    {
        // Coalesce bursts of FFT lines into one redraw per UI frame.
        if (_redrawQueued) return;
        _redrawQueued = true;
        Dispatcher.UIThread.Post(() => { _redrawQueued = false; InvalidateVisual(); }, DispatcherPriority.Render);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background, bounds);
        var plot = new Rect(0, 0, bounds.Width, Math.Max(0, bounds.Height - AxisHeight));
        var rows = Buffer?.Snapshot() ?? [];

        if (rows.Count == 0)
        {
            var hint = Text("No waterfall data yet.", 12, AxisBrush);
            context.DrawText(hint, new Point((plot.Width - hint.Width) / 2, (plot.Height - hint.Height) / 2));
        }
        else if (plot.Width >= 1 && plot.Height >= RowHeight)
        {
            var visible = Math.Min(rows.Count, (int)(plot.Height / RowHeight));
            var bins = rows.Take(visible).Max(r => r.Length);
            if (bins <= 0) bins = DefaultBins;
            var bmp = EnsureBitmap(bins, visible);
            Fill(bmp, rows, visible, bins);
            context.DrawImage(bmp, new Rect(0, 0, bins, visible), new Rect(0, 0, plot.Width, visible * RowHeight));
        }

        DrawAxis(context, new Rect(0, plot.Bottom, bounds.Width, AxisHeight));
    }

    private WriteableBitmap EnsureBitmap(int width, int height)
    {
        if (_bitmap is { } b && b.PixelSize.Width == width && b.PixelSize.Height == height) return b;
        _bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        return _bitmap;
    }

    private static void Fill(WriteableBitmap bmp, IReadOnlyList<int[]> rows, int visible, int bins)
    {
        int min = int.MaxValue, max = int.MinValue;
        for (var r = 0; r < visible; r++)
            foreach (var v in rows[r]) { if (v < min) min = v; if (v > max) max = v; }
        var span = Math.Max(1, max - min);

        var pixels = new int[bins * visible];
        for (var r = 0; r < visible; r++)
        {
            var row = rows[r];
            for (var x = 0; x < bins; x++)
                pixels[r * bins + x] = x < row.Length ? ColorMap((row[x] - min) / (double)span) : unchecked((int)0xFF000000);
        }
        using var fb = bmp.Lock();
        for (var r = 0; r < visible; r++)
            Marshal.Copy(pixels, r * bins, fb.Address + r * fb.RowBytes, bins);
    }

    /// <summary>0..1 → BGRA: dark blue → blue → cyan → yellow → red (the usual SDR waterfall ramp).</summary>
    internal static int ColorMap(double t)
    {
        t = Math.Clamp(double.IsNaN(t) ? 0 : t, 0, 1);
        (double R, double G, double B)[] stops = [(0.02, 0.03, 0.12), (0.05, 0.20, 0.75), (0.0, 0.85, 0.95), (1.0, 0.95, 0.10), (0.95, 0.10, 0.05)];
        var pos = t * (stops.Length - 1);
        var i = Math.Min((int)pos, stops.Length - 2);
        var f = pos - i;
        var (r0, g0, b0) = stops[i];
        var (r1, g1, b1) = stops[i + 1];
        int R = (int)Math.Round(255 * (r0 + (r1 - r0) * f)), G = (int)Math.Round(255 * (g0 + (g1 - g0) * f)), B = (int)Math.Round(255 * (b0 + (b1 - b0) * f));
        return unchecked((int)(0xFF000000u | ((uint)R << 16) | ((uint)G << 8) | (uint)B));
    }

    private void DrawAxis(DrawingContext context, Rect axis)
    {
        context.DrawLine(TickPen, axis.TopLeft, axis.TopRight);
        foreach (var x in new[] { 0.5, axis.Width / 2, axis.Width - 0.5 })
            context.DrawLine(TickPen, new Point(x, axis.Top), new Point(x, axis.Top + 4));

        var lower = Text(LowerLabel ?? "", 11, AxisBrush);
        var center = Text(CenterLabel ?? "", 11, AxisBrush);
        var upper = Text(UpperLabel ?? "", 11, AxisBrush);
        var y = axis.Top + 3;
        context.DrawText(lower, new Point(2, y));
        context.DrawText(center, new Point((axis.Width - center.Width) / 2, y));
        context.DrawText(upper, new Point(axis.Width - upper.Width - 2, y));
    }

    private static FormattedText Text(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelFace, size, brush);
}
