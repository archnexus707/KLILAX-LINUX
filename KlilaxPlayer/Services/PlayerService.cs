using System;
using System.Windows.Threading;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Models;
using NAudio.CoreAudioApi;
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
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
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

            // Try WasapiOut (honoring the chosen device) first; fall back to WaveOutEvent.
            try
            {
                _output = CreateOutput();
                _output.Init(_chain.Output);
            }
            catch
            {
                _output?.Dispose();
                _output = new WaveOutEvent { DesiredLatency = 120 };
                _output.Init(_chain.Output);
            }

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

    /// <summary>True when Windows reports at least one active playback endpoint.</summary>
    public static bool HasActiveAudioDevice()
    {
        try
        {
            using var enumr = new MMDeviceEnumerator();
            return enumr.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active).Count > 0;
        }
        catch { return false; }
    }

    /// <summary>Whether the active output is worn on the ears (headphones/headset/
    /// earbuds) — the only setups where the 8D binaural effect fully works.
    /// Null when Windows can't tell us.</summary>
    public static bool? CurrentOutputIsHeadphones()
    {
        try
        {
            using var enumr = new MMDeviceEnumerator();
            var id = ServiceHost.Settings.OutputDeviceId;
            MMDevice dev;
            if (!string.IsNullOrEmpty(id))
            {
                dev = enumr.GetDevice(id);
                if (dev.State != DeviceState.Active)
                    dev = enumr.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }
            else
            {
                dev = enumr.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            }
            var ff = GetFormFactor(dev);
            if (ff.HasValue) return ff is 3 or 5 or 6; // Headphones, Headset, Handset
            var name = dev.FriendlyName.ToLowerInvariant();
            if (name.Contains("headphone") || name.Contains("headset") ||
                name.Contains("earbud") || name.Contains("buds") || name.Contains("pods"))
                return true;
            return false;
        }
        catch { return null; }
    }

    /// <summary>Raw EndpointFormFactor value (1=speakers, 3=headphones, 5=headset...), or null.</summary>
    public static uint? GetFormFactor(MMDevice dev)
    {
        try
        {
            if (dev.Properties.Contains(PropertyKeys.PKEY_AudioEndpoint_FormFactor)
                && dev.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value is uint v)
                return v;
        }
        catch { }
        return null;
    }

    public static string FormFactorLabel(MMDevice dev) => GetFormFactor(dev) switch
    {
        1 => "speakers",
        2 => "line out",
        3 => "headphones",
        5 => "headset",
        6 => "handset",
        8 => "S/PDIF",
        9 => "display audio",
        _ => ""
    };

    private void OnStopped(object? sender, StoppedEventArgs e)
    {
        // Only a fully drained source counts as a natural end — position
        // heuristics misfire under tempo shift, and device errors must not
        // auto-advance into the same failure on the next track.
        var endedNaturally = e.Exception == null && _chain?.ReachedEnd == true;
        PlaybackStateChanged?.Invoke();
        if (endedNaturally) Ended?.Invoke();
    }

    private static IWavePlayer CreateOutput()
    {
        var devId = ServiceHost.Settings.OutputDeviceId;
        try
        {
            if (!string.IsNullOrEmpty(devId))
            {
                using var enumr = new MMDeviceEnumerator();
                var dev = enumr.GetDevice(devId);
                if (dev.State == DeviceState.Active)
                    return new WasapiOut(dev, AudioClientShareMode.Shared, true, 100);
            }
        }
        catch { /* device gone — fall through to default */ }
        return new WasapiOut(AudioClientShareMode.Shared, 100);
    }

    /// <summary>Switch output device, live: keeps the chain (and position) and
    /// re-opens only the output. Null id = system default.</summary>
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
        try
        {
            _output = CreateOutput();
            _output.Init(_chain.Output);
        }
        catch
        {
            try { _output?.Dispose(); } catch { }
            _output = new WaveOutEvent { DesiredLatency = 120 };
            _output.Init(_chain.Output);
        }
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
