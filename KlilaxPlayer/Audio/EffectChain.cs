using System;
using System.Text.RegularExpressions;
using KlilaxPlayer.Models;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using SoundTouch;
using SoundTouch.Net.NAudioSupport;

namespace KlilaxPlayer.Audio;

/// <summary>
/// Orchestrates the KLILAX audio effect chain in one place so the rest of the
/// app can flip effects on/off without touching NAudio internals. Chain order:
///
///   file → SoundTouch (Slowed/Nightcore) → 8D panner → Freeverb reverb
///        → 10-band EQ (+ bass boost) → FFT analyser (spectrum tap) → WasapiOut
/// </summary>
public sealed class EffectChain : IDisposable
{
    public enum Speed { Normal, Slowed, Nightcore }

    private readonly AudioFileReader _reader;
    private readonly SoundTouchProcessor _stProcessor;
    private readonly SoundTouchWaveProvider _stProvider;
    private readonly ISampleProvider _stereo;

    public PannerSampleProvider Panner { get; }
    public FreeverbSampleProvider Reverb { get; }
    public EqualizerSampleProvider Eq { get; }
    public FftAnalyser Fft { get; }

    public ISampleProvider Output { get; }
    public AudioFileReader Source => _reader;

    /// <summary>Set once the chain has drained the source completely — the
    /// reliable end-of-track signal (position heuristics fail under tempo shift).</summary>
    public bool ReachedEnd { get; private set; }

    private Speed _speed = Speed.Normal;
    private double _rate = 1.0;

    public Speed CurrentSpeed
    {
        get => _speed;
        set
        {
            _speed = value;
            // Rate (not Tempo): authentic slowed/nightcore shifts pitch with speed.
            _rate = value switch
            {
                Speed.Slowed => 0.85,
                Speed.Nightcore => 1.22,
                _ => 1.0
            };
            _stProvider.Rate = _rate;
        }
    }

    public EffectChain(string filePath)
    {
        _reader = new AudioFileReader(filePath);
        // SoundTouch expects an IWaveProvider (byte). Convert reader to bytes and wrap.
        var pcm = _reader.ToWaveProvider();
        _stProcessor = new SoundTouchProcessor();
        _stProvider = new SoundTouchWaveProvider(pcm, _stProcessor) { Tempo = 1.0 };

        // Back to samples (float)
        _stereo = new WaveToSampleProvider(_stProvider);
        if (_stereo.WaveFormat.Channels == 1)
        {
            _stereo = new MonoToStereoSampleProvider(_stereo);
        }

        Panner = new PannerSampleProvider(_stereo);
        Reverb = new FreeverbSampleProvider(Panner);
        Eq = new EqualizerSampleProvider(Reverb);
        Fft = new FftAnalyser(Eq);
        Output = new EndTap(Fft, this);
    }

    public TimeSpan Position
    {
        get => TimeSpan.FromSeconds(_reader.CurrentTime.TotalSeconds / _rate);
        set
        {
            var fileTime = TimeSpan.FromSeconds(Math.Clamp(value.TotalSeconds * _rate, 0, _reader.TotalTime.TotalSeconds));
            _reader.CurrentTime = fileTime;
            try { _stProcessor.Clear(); } catch { }
            ReachedEnd = false;
        }
    }
    public TimeSpan Duration => TimeSpan.FromSeconds(_reader.TotalTime.TotalSeconds / _rate);
    public float Volume { get => _reader.Volume; set => _reader.Volume = Math.Clamp(value, 0f, 1f); }

    /// <summary>Apply the AUTO rule: inspect the title (and file name if title is empty).</summary>
    public void ApplyAuto(Track track)
    {
        var name = string.IsNullOrWhiteSpace(track.Title) ? System.IO.Path.GetFileNameWithoutExtension(track.Path) : track.Title;
        name = name.ToLowerInvariant();

        if (Regex.IsMatch(name, @"\bslowed\b|slow[\s\-]*down"))
        {
            CurrentSpeed = Speed.Slowed;
        }
        else if (Regex.IsMatch(name, @"\bnightcore\b|sped[\s\-]*up"))
        {
            CurrentSpeed = Speed.Nightcore;
        }

        if (Regex.IsMatch(name, @"\b8d\b"))
        {
            Panner.Enabled = true;
        }
        if (Regex.IsMatch(name, @"\breverb\b"))
        {
            Reverb.Enabled = true;
        }
    }

    public void Dispose()
    {
        try { _reader?.Dispose(); } catch { }
    }

    private sealed class EndTap : ISampleProvider
    {
        private readonly ISampleProvider _inner;
        private readonly EffectChain _owner;
        public EndTap(ISampleProvider inner, EffectChain owner) { _inner = inner; _owner = owner; }
        public WaveFormat WaveFormat => _inner.WaveFormat;
        public int Read(float[] buffer, int offset, int count)
        {
            int n = _inner.Read(buffer, offset, count);
            if (n == 0) _owner.ReachedEnd = true;
            return n;
        }
    }
}
