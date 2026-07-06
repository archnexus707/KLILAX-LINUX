using System;
using KlilaxPlayer.Models;

namespace KlilaxPlayer.Services;

/// <summary>
/// Linux placeholder for the Windows System Media Transport Controls. A full MPRIS
/// (D-Bus) implementation can slot in here later so the desktop panels on XFCE,
/// GNOME and KDE show track info and the hardware media keys work. Safe no-op for now.
/// </summary>
public sealed class SystemMediaService : IDisposable
{
    public SystemMediaService() { }

    public void UpdateNowPlaying(Track? t, bool isPlaying) { }

    public void UpdatePlaybackState(bool isPlaying) { }

    public void Dispose() { }
}
