using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Models;
using NAudio.Wave;

namespace KlilaxPlayer.Services;

public sealed record ExportProgress(double Percent, string Stage);

/// <summary>
/// Offline processed-audio export. Renders the source through a fresh copy of
/// the effect chain (matching the current settings) to a wav or mp3 file, as
/// fast as the machine can pull samples.
/// </summary>
public sealed class ExportService
{
    public static async Task ExportAsync(
        Track track,
        string outputPath,
        EffectChain templateChain,
        IProgress<ExportProgress>? progress = null,
        CancellationToken ct = default)
    {
        await Task.Run(() =>
        {
            using var chain = new EffectChain(track.Path);
            // Match the effect state
            chain.CurrentSpeed = templateChain.CurrentSpeed;
            chain.Panner.Enabled = templateChain.Panner.Enabled;
            chain.Panner.Speed = templateChain.Panner.Speed;
            chain.Reverb.SetRoom(templateChain.Reverb.CurrentRoom);
            chain.Reverb.Enabled = templateChain.Reverb.Enabled;
            for (int b = 0; b < templateChain.Eq.BandGains.Length; b++)
                chain.Eq.SetBand(b, templateChain.Eq.BandGains[b]);
            chain.Eq.SetBassBoost(templateChain.Eq.BassBoostDb);

            var sp = chain.Output;
            var duration = chain.Duration;
            long totalFrames = (long)(duration.TotalSeconds * sp.WaveFormat.SampleRate);
            long framesRead = 0;

            var buffer = new float[sp.WaveFormat.SampleRate * sp.WaveFormat.Channels];

            var isMp3 = outputPath.EndsWith(".mp3", StringComparison.OrdinalIgnoreCase);
            if (isMp3)
            {
                // Encode with ffmpeg's libmp3lame: feed it 16-bit PCM on stdin.
                var psi = new ProcessStartInfo("ffmpeg") { RedirectStandardInput = true, RedirectStandardError = true, UseShellExecute = false };
                foreach (var a in new[] { "-hide_banner", "-loglevel", "error", "-y",
                    "-f", "s16le", "-ar", sp.WaveFormat.SampleRate.ToString(), "-ac", sp.WaveFormat.Channels.ToString(),
                    "-i", "pipe:0", "-codec:a", "libmp3lame", "-qscale:a", "2", outputPath })
                    psi.ArgumentList.Add(a);
                using var proc = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg could not be started");
                var stdin = proc.StandardInput.BaseStream;
                var pcmBytes = new byte[buffer.Length * 2];
                int samplesRead;
                while ((samplesRead = sp.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    for (int i = 0; i < samplesRead; i++)
                    {
                        var s = Math.Clamp(buffer[i], -1f, 1f);
                        short v = (short)(s * short.MaxValue);
                        pcmBytes[i * 2] = (byte)(v & 0xff);
                        pcmBytes[i * 2 + 1] = (byte)((v >> 8) & 0xff);
                    }
                    stdin.Write(pcmBytes, 0, samplesRead * 2);
                    framesRead += samplesRead / sp.WaveFormat.Channels;
                    progress?.Report(new ExportProgress(Math.Min(1, framesRead / (double)totalFrames), "Rendering"));
                }
                stdin.Flush();
                stdin.Close();
                proc.WaitForExit();
            }
            else
            {
                using var wav = new WaveFileWriter(outputPath, WaveFormat.CreateIeeeFloatWaveFormat(sp.WaveFormat.SampleRate, sp.WaveFormat.Channels));
                int samplesRead;
                while ((samplesRead = sp.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    wav.WriteSamples(buffer, 0, samplesRead);
                    framesRead += samplesRead / sp.WaveFormat.Channels;
                    progress?.Report(new ExportProgress(Math.Min(1, framesRead / (double)totalFrames), "Rendering"));
                }
            }

            progress?.Report(new ExportProgress(1, "Done"));
        }, ct);
    }
}
