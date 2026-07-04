using System;
using NAudio.Dsp;
using NAudio.Wave;

namespace KlilaxPlayer.Audio;

/// <summary>
/// A tap that feeds samples through an FFT for a smooth neon spectrum.
/// Size is 1024, so 512 output bins. Windowed with Hamming.
/// </summary>
public sealed class FftAnalyser : ISampleProvider
{
    private const int FftM = 10;    // 2^10 = 1024
    private const int FftSize = 1 << FftM;

    private readonly ISampleProvider _source;
    private readonly Complex[] _fftBuffer = new Complex[FftSize];
    private int _fftPos;
    private readonly float[] _spectrum = new float[FftSize / 2];
    private readonly object _lock = new();

    public FftAnalyser(ISampleProvider source) { _source = source; }
    public WaveFormat WaveFormat => _source.WaveFormat;

    public float[] SnapshotSpectrum()
    {
        lock (_lock)
        {
            var copy = new float[_spectrum.Length];
            Array.Copy(_spectrum, copy, _spectrum.Length);
            return copy;
        }
    }

    public int Read(float[] buffer, int offset, int count)
    {
        int read = _source.Read(buffer, offset, count);
        int ch = _source.WaveFormat.Channels;
        int usable = read - (read % ch); // only complete frames — a partial tail would index past the read
        for (int i = 0; i < usable; i += ch)
        {
            // Mono-sum
            float mono = 0;
            for (int c = 0; c < ch; c++) mono += buffer[offset + i + c];
            mono /= ch;

            // Hamming window
            float w = (float)(0.54 - 0.46 * Math.Cos(2 * Math.PI * _fftPos / (FftSize - 1)));
            _fftBuffer[_fftPos].X = mono * w;
            _fftBuffer[_fftPos].Y = 0;
            _fftPos++;

            if (_fftPos >= FftSize)
            {
                _fftPos = 0;
                FastFourierTransform.FFT(true, FftM, _fftBuffer);
                lock (_lock)
                {
                    for (int b = 0; b < _spectrum.Length; b++)
                    {
                        float x = _fftBuffer[b].X;
                        float y = _fftBuffer[b].Y;
                        // magnitude, smoothed a little
                        float mag = (float)Math.Sqrt(x * x + y * y);
                        _spectrum[b] = _spectrum[b] * 0.6f + mag * 0.4f;
                    }
                }
            }
        }
        return read;
    }
}
