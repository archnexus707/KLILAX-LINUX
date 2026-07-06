using System;
using Avalonia.Controls;

namespace KlilaxPlayer.Services;

/// <summary>
/// Linux placeholder for Windows global hotkeys. System-wide media hotkeys on Linux
/// are desktop-specific (X11 XGrabKey); this can be implemented later. In-app keyboard
/// shortcuts still work while the window is focused.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    public GlobalHotkeyService(Window owner) { }

    public void Register() { }

    public void Dispose() { }
}
