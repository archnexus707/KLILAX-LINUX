using System;
using System.Diagnostics;
using System.Threading;
using NAudio.Wave;

namespace KlilaxPlayer.Audio;

/// <summary>
/// Linux audio output. Streams the effect chain's PCM to the system audio through
/// a pipe to PipeWire's pw-cat (or ffplay as a fallback). Implements NAudio's
/// IWavePlayer so PlayerService drives it exactly like WasapiOut did on Windows.
/// A background thread pulls from the wave provider and writes to the player's
/// stdin; the write blocks to pace playback in real time.
/// </summary>
public sealed class PipeOut : IWavePlayer
{
    private IWaveProvider? _provider;
    private Process? _proc;
    private Thread? _feed;
    private volatile bool _running;
    private volatile bool _paused;
    private PlaybackState _state = PlaybackState.Stopped;
    private readonly object _lock = new();

    // Real volume is applied upstream in the effect chain; this satisfies the interface.
    public float Volume { get; set; } = 1f;
    public PlaybackState PlaybackState => _state;
    public WaveFormat OutputWaveFormat => _provider?.WaveFormat ?? WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
    public event EventHandler<StoppedEventArgs>? PlaybackStopped;

    public void Init(IWaveProvider waveProvider) => _provider = waveProvider;

    public void Play()
    {
        lock (_lock)
        {
            if (_state == PlaybackState.Paused) { _paused = false; _state = PlaybackState.Playing; return; }
            if (_state == PlaybackState.Playing) return;
            if (_provider == null) return;

            _proc = StartPlayer(_provider.WaveFormat);
            _running = true; _paused = false;
            _state = PlaybackState.Playing;
            _feed = new Thread(FeedLoop) { IsBackground = true, Name = "KlilaxAudioFeed" };
            _feed.Start();
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (_state != PlaybackState.Playing) return;
            _paused = true;
            _state = PlaybackState.Paused;
        }
    }

    public void Stop()
    {
        Thread? feed;
        lock (_lock)
        {
            if (_state == PlaybackState.Stopped) return;
            _running = false; _paused = false;
            _state = PlaybackState.Stopped;
            feed = _feed; _feed = null;
        }
        feed?.Join(600);
        KillPlayer();
    }

    private void FeedLoop()
    {
        var buf = new byte[8192];   // ~46 ms of 44.1 kHz float stereo per chunk
        Exception? error = null;
        try
        {
            var stdin = _proc!.StandardInput.BaseStream;
            while (_running)
            {
                if (_paused) { Thread.Sleep(15); continue; }
                int n = _provider!.Read(buf, 0, buf.Length);
                if (n == 0) break;                 // natural end of track
                stdin.Write(buf, 0, n);            // blocks to pace in real time
            }
            try { _proc?.StandardInput.BaseStream.Flush(); } catch { }
        }
        catch (Exception ex)
        {
            if (_running) error = ex;              // ignore errors caused by an explicit Stop
        }
        _running = false;
        lock (_lock) { _state = PlaybackState.Stopped; }
        KillPlayer();
        PlaybackStopped?.Invoke(this, new StoppedEventArgs(error));
    }

    private static Process StartPlayer(WaveFormat fmt)
    {
        int rate = fmt.SampleRate, ch = fmt.Channels;
        if (Which("pw-cat"))
        {
            var psi = new ProcessStartInfo("pw-cat") { RedirectStandardInput = true, UseShellExecute = false };
            foreach (var a in new[] { "-p", "--raw", "--format", "f32", "--rate", rate.ToString(), "--channels", ch.ToString(), "-" })
                psi.ArgumentList.Add(a);
            return Process.Start(psi)!;
        }
        var f = new ProcessStartInfo("ffplay") { RedirectStandardInput = true, UseShellExecute = false };
        foreach (var a in new[] { "-f", "f32le", "-ar", rate.ToString(), "-ac", ch.ToString(), "-i", "pipe:0", "-nodisp", "-autoexit", "-loglevel", "error" })
            f.ArgumentList.Add(a);
        return Process.Start(f)!;
    }

    private void KillPlayer()
    {
        var p = Interlocked.Exchange(ref _proc, null);
        if (p == null) return;
        try
        {
            if (!p.HasExited)
            {
                try { p.StandardInput.Close(); } catch { }
                if (!p.WaitForExit(300)) p.Kill(true);
            }
        }
        catch { }
        try { p.Dispose(); } catch { }
    }

    private static bool Which(string cmd)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("which", cmd) { RedirectStandardOutput = true, UseShellExecute = false })!;
            p.WaitForExit(1000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    public void Dispose() => Stop();
}
