using System;
using System.IO;
using KlilaxPlayer.Models;
using Windows.Media;
using Windows.Media.Playback;
using Windows.Storage.Streams;

namespace KlilaxPlayer.Services;

/// <summary>
/// Wires Windows System Media Transport Controls — the overlay + hardware
/// media keys (play/pause/next/prev) get to work automatically.
/// </summary>
public sealed class SystemMediaService : IDisposable
{
    private readonly MediaPlayer _mp = new();
    private readonly SystemMediaTransportControls _smtc;
    private InMemoryRandomAccessStream? _artStream;

    public SystemMediaService()
    {
        // MediaPlayer here is only for surfacing SMTC. We never play audio through it.
        _smtc = _mp.SystemMediaTransportControls;
        _smtc.IsEnabled = true;
        _smtc.IsPlayEnabled = true;
        _smtc.IsPauseEnabled = true;
        _smtc.IsNextEnabled = true;
        _smtc.IsPreviousEnabled = true;
        _smtc.ButtonPressed += OnButtonPressed;
        _mp.CommandManager.IsEnabled = false;
    }

    public void UpdateNowPlaying(Track? t, bool isPlaying)
    {
        try
        {
            var du = _smtc.DisplayUpdater;
            du.Type = MediaPlaybackType.Music;
            if (t == null)
            {
                du.MusicProperties.Title = "";
                du.MusicProperties.Artist = "";
                _smtc.PlaybackStatus = MediaPlaybackStatus.Stopped;
            }
            else
            {
                du.MusicProperties.Title = t.Title ?? "";
                du.MusicProperties.Artist = t.Artist ?? "";
                du.MusicProperties.AlbumTitle = t.Album ?? "";
                if (t.ArtBytes != null && t.ArtBytes.Length > 0)
                {
                    try
                    {
                        _artStream?.Dispose(); // release the previous track's thumbnail stream
                        _artStream = new InMemoryRandomAccessStream();
                        using var writer = new DataWriter(_artStream.GetOutputStreamAt(0));
                        writer.WriteBytes(t.ArtBytes);
                        writer.StoreAsync().AsTask().Wait();
                        writer.DetachStream();
                        du.Thumbnail = RandomAccessStreamReference.CreateFromStream(_artStream);
                    }
                    catch { }
                }
                _smtc.PlaybackStatus = isPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
            }
            du.Update();
        }
        catch { }
    }

    public void UpdatePlaybackState(bool isPlaying)
    {
        try { _smtc.PlaybackStatus = isPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused; } catch { }
    }

    private void OnButtonPressed(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
    {
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            switch (args.Button)
            {
                case SystemMediaTransportControlsButton.Play:
                    if (ServiceHost.Player.Current != null) ServiceHost.Player.Resume();
                    break;
                case SystemMediaTransportControlsButton.Pause:
                    ServiceHost.Player.Pause();
                    break;
                case SystemMediaTransportControlsButton.Next:
                    var next = ServiceHost.Queue.Next(userInitiated: true);
                    if (next != null) ServiceHost.Player.Play(next);
                    break;
                case SystemMediaTransportControlsButton.Previous:
                    var prev = ServiceHost.Queue.Previous();
                    if (prev != null) ServiceHost.Player.Play(prev);
                    break;
            }
        });
    }

    public void Dispose()
    {
        try
        {
            _smtc.ButtonPressed -= OnButtonPressed;
            _smtc.IsEnabled = false;
            _artStream?.Dispose();
            _mp.Dispose();
        }
        catch { }
    }
}
