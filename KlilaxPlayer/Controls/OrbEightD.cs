using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KlilaxPlayer.Services;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace KlilaxPlayer.Controls;

/// <summary>
/// The interactive KLILAX 8D orb: a glowing sphere with a dot orbiting in real
/// time synced to the pan phase. Left-drag to steer the pan by hand, release to
/// resume the auto orbit.
/// </summary>
public sealed class OrbEightD : SKElement
{
    private readonly DispatcherTimer _timer;
    private bool _dragging;

    public OrbEightD()
    {
        PaintSurface += OnPaint;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += (_, _) => InvalidateVisual();
        Loaded += (_, _) => _timer.Start();
        Unloaded += (_, _) => _timer.Stop();

        MouseLeftButtonDown += OnDown;
        MouseMove += OnMove;
        MouseLeftButtonUp += OnUp;
        // No MouseLeave handler: the mouse is captured, so drags intentionally
        // keep steering the pan when the cursor slips outside the orb box.
        Cursor = Cursors.Hand;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        UpdateManualPan(e.GetPosition(this));
        CaptureMouse();
    }
    private void OnMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        UpdateManualPan(e.GetPosition(this));
    }
    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragging) EndDrag();
    }

    private void EndDrag()
    {
        _dragging = false;
        var chain = ServiceHost.Player.Chain;
        chain?.Panner.SetManualPan(null);
        ReleaseMouseCapture();
    }

    private void UpdateManualPan(Point p)
    {
        var chain = ServiceHost.Player.Chain;
        if (chain == null || ActualWidth <= 0) return; // 0-width would push NaN into the audio buffer
        double norm = Math.Clamp(p.X / ActualWidth, 0, 1);
        chain.Panner.SetManualPan(norm);
    }

    private void OnPaint(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        var w = e.Info.Width;
        var h = e.Info.Height;
        var cx = w / 2f;
        var cy = h / 2f;
        var radius = Math.Min(w, h) / 2f * 0.55f;

        using var bgGlow = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(cx, cy),
                radius * 1.6f,
                new[]
                {
                    new SKColor(0xFF, 0x1E, 0x3C, 0x60),
                    new SKColor(0xFF, 0x1E, 0x3C, 0x14),
                    new SKColor(0x00, 0x00, 0x00, 0x00)
                },
                new float[] { 0f, 0.55f, 1f },
                SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(cx, cy, radius * 1.6f, bgGlow);

        // Sphere body with subtle gradient
        using var sphereFill = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Shader = SKShader.CreateRadialGradient(
                new SKPoint(cx - radius * 0.3f, cy - radius * 0.4f),
                radius,
                new[]
                {
                    new SKColor(0x2A, 0x1A, 0x28, 0xFF),
                    new SKColor(0x0F, 0x0A, 0x14, 0xFF)
                },
                null,
                SKShaderTileMode.Clamp)
        };
        canvas.DrawCircle(cx, cy, radius, sphereFill);

        using var sphereStroke = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            Color = new SKColor(0xFF, 0x1E, 0x3C, 0xA0)
        };
        canvas.DrawCircle(cx, cy, radius, sphereStroke);

        // Latitudes for depth cue
        using var lat = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1f,
            Color = new SKColor(0xFF, 0x1E, 0x3C, 0x36)
        };
        for (int i = 1; i <= 4; i++)
        {
            var ry = radius * i / 5f;
            canvas.DrawOval(cx, cy, radius, ry, lat);
        }

        var chain = ServiceHost.Player.Chain;
        if (chain != null)
        {
            var pan = chain.Panner.CurrentPan; // 0..1
            var angle = (pan - 0.5) * Math.PI; // -pi/2 .. +pi/2
            var dotX = cx + radius * (float)Math.Sin(angle);
            var dotY = cy + radius * 0.15f * (float)Math.Cos(angle * 2);

            using var dotGlow = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xFF, 0x1E, 0x3C, 0xC8),
                ImageFilter = SKImageFilter.CreateBlur(10, 10)
            };
            using var dot = new SKPaint
            {
                IsAntialias = true,
                Color = new SKColor(0xFF, 0x8A, 0xA6, 0xFF)
            };
            canvas.DrawCircle(dotX, dotY, 14, dotGlow);
            canvas.DrawCircle(dotX, dotY, 8, dot);
        }
    }
}
