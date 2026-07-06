using System;
using System.Diagnostics;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace KlilaxPlayer.Audio;

/// <summary>
/// Cross-platform decoder. Shells out to ffmpeg to decode any supported file
/// (mp3, flac, wav, ogg, m4a, aac, wma...) to 44.1 kHz stereo 32-bit float PCM,
/// held in memory. Gives us seek, duration and volume without Windows codecs.
/// Drop-in replacement for NAudio's AudioFileReader inside the effect chain.
/// </summary>
public sealed class FfmpegReader : ISampleProvider, IDisposable
{
    public const int SampleRate = 44100;
    public const int Channels = 2;

    private readonly float[] _samples;   // interleaved stereo
    private int _pos;                    // index into _samples (interleaved floats)
    private float _volume = 1f;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SampleRate, Channels);

    public FfmpegReader(string filePath)
    {
        _samples = Decode(filePath);
    }

    private static float[] Decode(string filePath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-loglevel"); psi.ArgumentList.Add("error");
        psi.ArgumentList.Add("-i"); psi.ArgumentList.Add(filePath);
        psi.ArgumentList.Add("-f"); psi.ArgumentList.Add("f32le");
        psi.ArgumentList.Add("-acodec"); psi.ArgumentList.Add("pcm_f32le");
        psi.ArgumentList.Add("-ac"); psi.ArgumentList.Add(Channels.ToString());
        psi.ArgumentList.Add("-ar"); psi.ArgumentList.Add(SampleRate.ToString());
        psi.ArgumentList.Add("pipe:1");

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("ffmpeg could not be started");
        using var ms = new MemoryStream();
        proc.StandardOutput.BaseStream.CopyTo(ms);
        // Drain stderr so a full pipe can never deadlock the decode.
        _ = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        var bytes = ms.ToArray();
        int floatCount = bytes.Length / sizeof(float);
        var samples = new float[floatCount];
        Buffer.BlockCopy(bytes, 0, samples, 0, floatCount * sizeof(float));
        return samples;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int available = _samples.Length - _pos;
        int n = Math.Min(count, available);
        if (n <= 0) return 0;
        if (_volume >= 0.999f)
        {
            Array.Copy(_samples, _pos, buffer, offset, n);
        }
        else
        {
            for (int i = 0; i < n; i++) buffer[offset + i] = _samples[_pos + i] * _volume;
        }
        _pos += n;
        return n;
    }

    public float Volume
    {
        get => _volume;
        set => _volume = Math.Clamp(value, 0f, 1f);
    }

    public TimeSpan TotalTime =>
        TimeSpan.FromSeconds((double)(_samples.Length / Channels) / SampleRate);

    public TimeSpan CurrentTime
    {
        get => TimeSpan.FromSeconds((double)(_pos / Channels) / SampleRate);
        set
        {
            double secs = Math.Clamp(value.TotalSeconds, 0, TotalTime.TotalSeconds);
            long frame = (long)(secs * SampleRate);
            int idx = (int)(frame * Channels);
            _pos = Math.Clamp(idx, 0, _samples.Length);
        }
    }

    /// <summary>32-bit IEEE float wave provider, matching AudioFileReader.ToWaveProvider().</summary>
    public IWaveProvider ToWaveProvider() => new SampleToWaveProvider(this);

    public void Dispose() { /* in-memory buffer, nothing to release */ }
}
