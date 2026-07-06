using System;
using Avalonia.Threading;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Models;
using NAudio.Wave;

namespace KlilaxPlayer.Services;

public sealed class PlayerService : IDisposable
{
    private readonly DispatcherTimer _timer;
    private IWavePlayer? _output;
    private EffectChain? _chain;
    private float _volume = 0.75f;

    public Track? Current { get; private set; }
    public bool IsPlaying => _output?.PlaybackState == PlaybackState.Playing;

    public EffectChain? Chain => _chain;

    /// <summary>Effect state that survives track changes; re-applied to each new chain.</summary>
    public EffectSettings Effects { get; } = new();

    public TimeSpan Position => _chain?.Position ?? TimeSpan.Zero;
    public TimeSpan Duration => _chain?.Duration ?? Current?.Duration ?? TimeSpan.Zero;

    public event Action? TrackChanged;
    public event Action? PlaybackStateChanged;
    public event Action? PositionChanged;
    public event Action? Ended;
    public event Action<string>? PlaybackFailed;

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 1f);
            if (_chain != null) _chain.Volume = _volume;
        }
    }

    public PlayerService()
    {
        // 100 ms: seek bars glide instead of jumping 4x a second.
        _timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(100) };
        _timer.Tick += (_, _) => PositionChanged?.Invoke();
        _timer.Start();
    }

    public void Play(Track track)
    {
        if (_chain != null) Effects.CaptureFrom(_chain);
        Stop();
        try
        {
            _chain = new EffectChain(track.Path) { Volume = _volume };
            Effects.ApplyTo(_chain);

            _output = new PipeOut();
            _output.Init(_chain.Output);
            _output.PlaybackStopped += OnStopped;
            _output.Play();
            Current = track;
            TrackChanged?.Invoke();
            PlaybackStateChanged?.Invoke();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Play failed: {ex}");
            Stop();
            PlaybackFailed?.Invoke(ex.Message);
        }
    }

    /// <summary>Linux always has a system audio sink available (PipeWire / ffplay).</summary>
    public static bool HasActiveAudioDevice() => true;

    /// <summary>Headphone / form-factor detection is Windows-only. On Linux we can't tell,
    /// so return null and the 8D guidance stays neutral.</summary>
    public static bool? CurrentOutputIsHeadphones() => null;

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        // Only a fully drained source counts as a natural end.
        var endedNaturally = e.Exception == null && _chain?.ReachedEnd == true;
        // The stop is raised on the audio feed thread; marshal to the UI thread.
        Dispatcher.UIThread.Post(() =>
        {
            PlaybackStateChanged?.Invoke();
            if (endedNaturally) Ended?.Invoke();
        });
    }

    /// <summary>Kept for API/settings parity. On Linux we use the system default sink;
    /// the id is remembered but playback always goes to the default output.</summary>
    public void SetOutputDevice(string? deviceId)
    {
        ServiceHost.Settings.OutputDeviceId = deviceId;
        ServiceHost.Settings.Save();
        if (_chain == null) return;

        bool wasPlaying = IsPlaying;
        if (_output != null)
        {
            _output.PlaybackStopped -= OnStopped;
            try { _output.Stop(); } catch { }
            try { _output.Dispose(); } catch { }
            _output = null;
        }
        _output = new PipeOut();
        _output.Init(_chain.Output);
        _output.PlaybackStopped += OnStopped;
        if (wasPlaying) _output.Play();
        PlaybackStateChanged?.Invoke();
    }

    public void Pause()
    {
        if (_output?.PlaybackState == PlaybackState.Playing)
        {
            _output.Pause();
            PlaybackStateChanged?.Invoke();
        }
    }

    public void Resume()
    {
        if (_output?.PlaybackState == PlaybackState.Paused)
        {
            _output.Play();
            PlaybackStateChanged?.Invoke();
        }
    }

    public void TogglePlayPause()
    {
        if (_output == null) return;
        if (_output.PlaybackState == PlaybackState.Playing) Pause();
        else Resume();
    }

    public void Seek(TimeSpan position)
    {
        if (_chain == null) return;
        var clamped = position < TimeSpan.Zero ? TimeSpan.Zero
                    : position > _chain.Duration ? _chain.Duration
                    : position;
        _chain.Position = clamped;
        PositionChanged?.Invoke();
    }

    public void Stop()
    {
        // Unhook first so the stop we trigger here never raises a spurious
        // Ended/PlaybackStateChanged against the next track's chain.
        if (_output != null) _output.PlaybackStopped -= OnStopped;
        try { _output?.Stop(); } catch { }
        try { _output?.Dispose(); } catch { }
        try { _chain?.Dispose(); } catch { }
        _output = null;
        _chain = null;
    }

    public void Dispose()
    {
        _timer.Stop();
        Stop();
    }
}
