using System;
using System.Windows;
using System.Windows.Threading;
using KlilaxPlayer.Services;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace KlilaxPlayer.Controls;

/// <summary>
/// Live spectrum bars driven by the FFT tap in the player chain. Neon red base,
/// smooth 60fps redraw via a DispatcherTimer at 60Hz.
/// </summary>
public sealed class SpectrumVisualizer : SKElement
{
    private readonly DispatcherTimer _timer;

    public SpectrumVisualizer()
    {
        PaintSurface += OnPaint;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => InvalidateVisual();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    private void OnPaint(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        var chain = ServiceHost.Player.Chain;
        if (chain == null) return;
        var spectrum = chain.Fft.SnapshotSpectrum();
        if (spectrum.Length == 0) return;

        var w = e.Info.Width;
        var h = e.Info.Height;
        int barCount = 64;
        float gap = 3f;
        if (w < barCount * 4 || h <= 4) return; // squeezed surface would produce negative bar widths
        float barWidth = (w - gap * (barCount - 1)) / (float)barCount;

        using var neon = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0xFF, 0x1E, 0x3C, 0xFF),
            ImageFilter = SKImageFilter.CreateBlur(4f, 6f)
        };
        using var neonFront = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = new SKColor(0xFF, 0x1E, 0x3C, 0xFF)
        };

        // Skip DC + take a log-space slice of the low half
        int fftLen = spectrum.Length;
        float maxAmp = 0.0001f;
        for (int i = 0; i < fftLen; i++) maxAmp = Math.Max(maxAmp, spectrum[i]);

        for (int b = 0; b < barCount; b++)
        {
            double t = b / (double)(barCount - 1);
            int idx = (int)Math.Pow(t, 2.2) * (fftLen - 1) / 1;
            idx = Math.Clamp((int)(Math.Pow(t, 2.2) * (fftLen - 1)), 1, fftLen - 1);

            float amp = spectrum[idx] / maxAmp;
            float barH = Math.Max(3, amp * h * 0.9f);

            float x = b * (barWidth + gap);
            var rect = new SKRect(x, h - barH, x + barWidth, h - 2);
            var round = new SKRoundRect(rect, barWidth * 0.4f, barWidth * 0.4f);
            canvas.DrawRoundRect(round, neon);
            canvas.DrawRoundRect(round, neonFront);
        }
    }
}
