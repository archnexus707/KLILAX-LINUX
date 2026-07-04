using System;
using NAudio.Dsp;
using NAudio.Wave;

namespace KlilaxPlayer.Audio;

public enum EqPreset { Flat, Bass, Vocal, Treble }

/// <summary>
/// 10-band graphic EQ using NAudio BiQuadFilter (peaking bands) plus a low-shelf
/// bass-boost stage. Presets from the spec:
///   FLAT   : all bands 0 dB
///   BASS   : boost the low third of bands (about +6 dB)
///   VOCAL  : boost the middle third
///   TREBLE : boost the high third
/// Bass boost is 0..+12 dB at 100 Hz low shelf.
/// </summary>
public sealed class EqualizerSampleProvider : ISampleProvider
{
    private static readonly float[] Centers =
        { 31f, 62f, 125f, 250f, 500f, 1_000f, 2_000f, 4_000f, 8_000f, 16_000f };

    private readonly ISampleProvider _source;
    private readonly int _channels;
    private readonly int _sampleRate;

    private BiQuadFilter[,] _bands = null!; // [channel, band]
    private BiQuadFilter[] _bassShelf = null!;

    private readonly float[] _gains = new float[Centers.Length];
    private float _bassBoostDb;
    private long _samplePos; // running counter so channel phase survives non-frame-aligned reads

    public bool Enabled { get; set; } = true;

    public float BassBoostDb => _bassBoostDb;

    public EqualizerSampleProvider(ISampleProvider source)
    {
        _source = source;
        _channels = source.WaveFormat.Channels;
        _sampleRate = source.WaveFormat.SampleRate;
        Build();
        SetPreset(EqPreset.Flat);
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public float[] BandGains => _gains;

    public void SetBand(int band, float gainDb)
    {
        if (band < 0 || band >= Centers.Length) return;
        _gains[band] = gainDb;
        for (int c = 0; c < _channels; c++)
            _bands[c, band] = BiQuadFilter.PeakingEQ(_sampleRate, Centers[band], 1.0f, gainDb);
    }

    public void SetPreset(EqPreset preset)
    {
        for (int b = 0; b < Centers.Length; b++)
        {
            float g = preset switch
            {
                EqPreset.Bass => b < Centers.Length / 3 ? 6f : 0f,
                EqPreset.Vocal => (b >= Centers.Length / 3 && b < 2 * Centers.Length / 3) ? 6f : 0f,
                EqPreset.Treble => b >= 2 * Centers.Length / 3 ? 6f : 0f,
                _ => 0f
            };
            SetBand(b, g);
        }
    }

    public void SetBassBoost(float db)
    {
        _bassBoostDb = Math.Clamp(db, 0f, 12f);
        for (int c = 0; c < _channels; c++)
            _bassShelf[c] = BiQuadFilter.LowShelf(_sampleRate, 100f, 0.7f, _bassBoostDb);
    }

    private void Build()
    {
        _bands = new BiQuadFilter[_channels, Centers.Length];
        _bassShelf = new BiQuadFilter[_channels];
        for (int c = 0; c < _channels; c++)
        {
            for (int b = 0; b < Centers.Length; b++)
                _bands[c, b] = BiQuadFilter.PeakingEQ(_sampleRate, Centers[b], 1.0f, 0f);
            _bassShelf[c] = BiQuadFilter.LowShelf(_sampleRate, 100f, 0.7f, 0f);
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int samplesRead = _source.Read(buffer, offset, count);
        if (!Enabled) { _samplePos += samplesRead; return samplesRead; }

        for (int i = 0; i < samplesRead; i++)
        {
            int c = (int)((_samplePos + i) % _channels);
            float v = buffer[offset + i];
            for (int b = 0; b < Centers.Length; b++) v = _bands[c, b].Transform(v);
            if (_bassBoostDb > 0f) v = _bassShelf[c].Transform(v);
            buffer[offset + i] = v;
        }
        _samplePos += samplesRead;
        return samplesRead;
    }
}
