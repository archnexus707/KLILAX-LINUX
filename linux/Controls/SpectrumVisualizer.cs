using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Controls;

/// <summary>
/// Live spectrum bars driven by the FFT tap in the player chain. Neon red bars,
/// ~60 fps redraw via a DispatcherTimer. Drawn with Avalonia's native
/// DrawingContext (the WPF version used SkiaSharp; the shape work is the same).
/// </summary>
public sealed class SpectrumVisualizer : Control
{
    private readonly DispatcherTimer _timer;
    private static readonly IBrush Neon = new SolidColorBrush(Color.FromRgb(0xFF, 0x1E, 0x3C));

    public SpectrumVisualizer()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _timer.Stop();
    }

    public override void Render(DrawingContext ctx)
    {
        var chain = ServiceHost.Player.Chain;
        if (chain == null) return;
        var spectrum = chain.Fft.SnapshotSpectrum();
        if (spectrum.Length == 0) return;

        double w = Bounds.Width, h = Bounds.Height;
        const int barCount = 64;
        const double gap = 3;
        if (w < barCount * 4 || h <= 4) return; // squeezed surface would give negative widths
        double barWidth = (w - gap * (barCount - 1)) / barCount;

        int fftLen = spectrum.Length;
        float maxAmp = 0.0001f;
        for (int i = 0; i < fftLen; i++) maxAmp = Math.Max(maxAmp, spectrum[i]);

        for (int b = 0; b < barCount; b++)
        {
            double t = b / (double)(barCount - 1);
            int idx = Math.Clamp((int)(Math.Pow(t, 2.2) * (fftLen - 1)), 1, fftLen - 1);
            float amp = spectrum[idx] / maxAmp;
            double barH = Math.Max(3, amp * h * 0.9);
            double x = b * (barWidth + gap);
            double top = h - barH;
            var rect = new RoundedRect(new Rect(x, top, barWidth, Math.Max(1, barH - 2)), barWidth * 0.4);
            ctx.DrawRectangle(Neon, null, rect);
        }
    }
}
