using System;
using NAudio.Wave;

namespace KlilaxPlayer.Audio;

/// <summary>
/// KLILAX 8D panner: an equal-power auto-panner. One full L→R→L loop over the
/// selected loop period. Also exposes the current phase so a visualizer can show
/// a dot orbiting a centre point in sync with the pan. Best on headphones.
/// SLOW = 16s, MED = 12s (default), FAST = 8s. Extra-fast "night drive" = 10s.
/// </summary>
public sealed class PannerSampleProvider : ISampleProvider
{
    public enum PanSpeed { Slow, Med, Fast, NightDrive }

    private readonly ISampleProvider _source;
    private readonly int _sampleRate;
    private readonly int _channels;

    private double _phase;
    private double _phaseIncrement;
    private PanSpeed _speed = PanSpeed.Med;
    private double? _manualPanOverride; // 0 = full left, 1 = full right

    public PannerSampleProvider(ISampleProvider source)
    {
        if (source.WaveFormat.Channels != 2)
            throw new ArgumentException("PannerSampleProvider requires a stereo input.");
        _source = source;
        _sampleRate = source.WaveFormat.SampleRate;
        _channels = source.WaveFormat.Channels;
        UpdateIncrement();
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public bool Enabled { get; set; }

    public PanSpeed Speed
    {
        get => _speed;
        set { _speed = value; UpdateIncrement(); }
    }

    /// <summary>Current normalized pan value 0..1 (0 = left, 1 = right).</summary>
    public double CurrentPan { get; private set; } = 0.5;

    /// <summary>Set a manual pan (from a mouse drag); pass null to release.</summary>
    public void SetManualPan(double? pan)
    {
        _manualPanOverride = pan.HasValue ? Math.Clamp(pan.Value, 0, 1) : (double?)null;
    }

    private void UpdateIncrement()
    {
        double loopSec = _speed switch
        {
            PanSpeed.Slow => 16.0,
            PanSpeed.Med => 12.0,
            PanSpeed.Fast => 8.0,
            PanSpeed.NightDrive => 10.0,
            _ => 12.0
        };
        _phaseIncrement = (2.0 * Math.PI) / (_sampleRate * loopSec);
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = _source.Read(buffer, offset, count);
        if (!Enabled) return samplesRead;

        // Process complete (L, R) pairs only — an odd tail would index past the read.
        int usable = samplesRead - (samplesRead % 2);
        for (int n = 0; n < usable; n += 2)
        {
            double pan;
            if (_manualPanOverride.HasValue)
            {
                pan = _manualPanOverride.Value;
                // Advance phase to match so releasing feels smooth
                _phase = Math.Asin(pan * 2 - 1);
            }
            else
            {
                pan = (Math.Sin(_phase) + 1) / 2.0;
                _phase += _phaseIncrement;
                if (_phase > Math.PI * 2) _phase -= Math.PI * 2;
            }
            CurrentPan = pan;

            double angle = pan * (Math.PI / 2);
            float left = buffer[offset + n];
            float right = buffer[offset + n + 1];

            buffer[offset + n] = (float)(left * Math.Cos(angle));
            buffer[offset + n + 1] = (float)(right * Math.Sin(angle));
        }
        return samplesRead;
    }
}
