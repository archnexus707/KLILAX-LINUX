using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KlilaxPlayer.Services;

/// <summary>
/// Registers Windows global hotkeys (media keys plus a few power-user combos)
/// via RegisterHotKey on a hidden message window.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;

    private const uint VK_MEDIA_NEXT_TRACK = 0xB0;
    private const uint VK_MEDIA_PREV_TRACK = 0xB1;
    private const uint VK_MEDIA_STOP = 0xB2;
    private const uint VK_MEDIA_PLAY_PAUSE = 0xB3;

    private HwndSource? _source;
    private readonly Window _owner;
    private bool _registered;

    public GlobalHotkeyService(Window owner) { _owner = owner; }

    public void Register()
    {
        var helper = new WindowInteropHelper(_owner);
        var handle = helper.EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        _source?.AddHook(WndProc);

        // Bare media keys are deliberately NOT registered: RegisterHotKey would
        // steal them system-wide from every other app; SMTC already handles them.
        // Ctrl+Alt+P / N / B — configurable in Settings later
        RegisterHotKey(handle, 5, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x50); // P
        RegisterHotKey(handle, 6, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x4E); // N
        RegisterHotKey(handle, 7, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 0x42); // B
        _registered = true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            _owner.Dispatcher.Invoke(() => Trigger(id));
            handled = true;
        }
        return IntPtr.Zero;
    }

    private static void Trigger(int id)
    {
        switch (id)
        {
            case 5: // Ctrl+Alt+P — Play/Pause
                if (ServiceHost.Player.Current != null) ServiceHost.Player.TogglePlayPause();
                break;
            case 6: // Ctrl+Alt+N — Next
                var n = ServiceHost.Queue.Next(userInitiated: true); if (n != null) ServiceHost.Player.Play(n);
                break;
            case 7: // Ctrl+Alt+B — Prev
                var p = ServiceHost.Queue.Previous(); if (p != null) ServiceHost.Player.Play(p);
                break;
        }
    }

    public void Dispose()
    {
        if (!_registered) return;
        try
        {
            var handle = new WindowInteropHelper(_owner).Handle;
            for (int i = 5; i <= 7; i++) UnregisterHotKey(handle, i);
            _source?.RemoveHook(WndProc);
        }
        catch { }
        _registered = false;
    }
}
