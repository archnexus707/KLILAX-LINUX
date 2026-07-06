using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Controls;

/// <summary>
/// The interactive KLILAX 8D orb: a glowing sphere with a dot orbiting in real
/// time synced to the pan phase. Left-drag to steer the pan by hand, release to
/// resume the auto orbit. Drawn with Avalonia's native DrawingContext.
/// </summary>
public sealed class OrbEightD : Control
{
    private readonly DispatcherTimer _timer;
    private bool _dragging;

    public OrbEightD()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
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

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            UpdateManualPan(e.GetPosition(this).X);
            e.Pointer.Capture(this);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging) UpdateManualPan(e.GetPosition(this).X);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging)
        {
            _dragging = false;
            ServiceHost.Player.Chain?.Panner.SetManualPan(null);
            e.Pointer.Capture(null);
        }
    }

    private void UpdateManualPan(double x)
    {
        var chain = ServiceHost.Player.Chain;
        if (chain == null || Bounds.Width <= 0) return; // 0-width would push NaN into the buffer
        double norm = Math.Clamp(x / Bounds.Width, 0, 1);
        chain.Panner.SetManualPan(norm);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 4 || h <= 4) return;
        double cx = w / 2, cy = h / 2;
        double radius = Math.Min(w, h) / 2 * 0.55;

        // Background glow (radial, fading to transparent)
        var glow = new RadialGradientBrush { Center = RelativePoint.Center, GradientOrigin = RelativePoint.Center };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x60, 0xFF, 0x1E, 0x3C), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x14, 0xFF, 0x1E, 0x3C), 0.55));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 1));
        ctx.DrawEllipse(glow, null, new Point(cx, cy), radius * 1.6, radius * 1.6);

        // Sphere body, highlight offset toward the top-left
        var sphere = new RadialGradientBrush
        {
            Center = new RelativePoint(0.35, 0.30, RelativeUnit.Relative),
            GradientOrigin = new RelativePoint(0.35, 0.30, RelativeUnit.Relative)
        };
        sphere.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0x2A, 0x1A, 0x28), 0));
        sphere.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0x0F, 0x0A, 0x14), 1));
        ctx.DrawEllipse(sphere, null, new Point(cx, cy), radius, radius);

        var stroke = new Pen(new SolidColorBrush(Color.FromArgb(0xA0, 0xFF, 0x1E, 0x3C)), 1.5);
        ctx.DrawEllipse(null, stroke, new Point(cx, cy), radius, radius);

        // Latitudes for depth cue
        var lat = new Pen(new SolidColorBrush(Color.FromArgb(0x36, 0xFF, 0x1E, 0x3C)), 1);
        for (int i = 1; i <= 4; i++)
        {
            double ry = radius * i / 5.0;
            ctx.DrawEllipse(null, lat, new Point(cx, cy), radius, ry);
        }

        var chain = ServiceHost.Player.Chain;
        if (chain != null)
        {
            double pan = chain.Panner.CurrentPan; // 0..1
            double angle = (pan - 0.5) * Math.PI;
            double dotX = cx + radius * Math.Sin(angle);
            double dotY = cy + radius * 0.15 * Math.Cos(angle * 2);
            // Glow disc approximating the Skia blur, then the bright core.
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0x1E, 0x3C)), null, new Point(dotX, dotY), 15, 15);
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xFF, 0x8A, 0xA6, 0xFF)), null, new Point(dotX, dotY), 8, 8);
        }
    }
}
