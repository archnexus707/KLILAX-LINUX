using System;
using System.Windows.Threading;

namespace KlilaxPlayer.Services;

/// <summary>
/// Simple sleep timer: after the chosen minutes, the volume fades out over 5s
/// then pauses. Cancellable by clearing the target time.
/// </summary>
public sealed class SleepTimerService : IDisposable
{
    private readonly DispatcherTimer _timer;
    private DateTime? _target;
    private float _fadeStartVolume;
    private DateTime? _fadeStart;

    public event Action? StateChanged;

    public bool IsActive => _target.HasValue;
    public DateTime? Target => _target;
    public TimeSpan Remaining
    {
        get
        {
            if (!_target.HasValue) return TimeSpan.Zero;
            var r = _target.Value - DateTime.UtcNow;
            return r < TimeSpan.Zero ? TimeSpan.Zero : r;
        }
    }

    public SleepTimerService()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    public void Set(TimeSpan duration)
    {
        _target = DateTime.UtcNow + duration;
        _fadeStart = null;
        StateChanged?.Invoke();
    }

    public void Cancel()
    {
        _target = null;
        _fadeStart = null;
        StateChanged?.Invoke();
    }

    private void Tick()
    {
        if (!_target.HasValue) return;

        var now = DateTime.UtcNow;
        var remaining = _target.Value - now;

        // Start fade 5 seconds before target
        if (remaining <= TimeSpan.FromSeconds(5) && _fadeStart == null)
        {
            _fadeStart = now;
            _fadeStartVolume = ServiceHost.Player.Volume;
        }

        if (_fadeStart.HasValue)
        {
            var elapsed = (now - _fadeStart.Value).TotalSeconds;
            if (elapsed >= 5)
            {
                ServiceHost.Player.Pause();
                // Restore volume for next session, cancel timer
                ServiceHost.Player.Volume = _fadeStartVolume;
                Cancel();
                return;
            }
            var v = (float)Math.Max(0, _fadeStartVolume * (1 - (elapsed / 5)));
            ServiceHost.Player.Volume = v;
        }
    }

    public void Dispose() => _timer.Stop();
}
