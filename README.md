# KLILAX Player

![KLILAX logo](KlilaxPlayer/Assets/logo.png)

KLILAX is a native Windows music player built around real-time audio effects. It plays your local library and lets you reshape any track live: 8D spatial orbit, slowed and nightcore speed modes, four reverb rooms, a 10-band equalizer with bass boost, and one-click mood presets that build a matching queue from your own files.

It is the Windows sibling of the [KLILAX Android app](https://github.com/archnexus707/KLILAX). Built with .NET 8, WPF and NAudio. Ships as a single self-contained executable, no runtime installation required.

## Download

Grab the latest `KLILAX-Setup.exe` from the [Releases](https://github.com/archnexus707/KLILAX-WIN/releases) page. The installer places the app in Program Files, creates Start Menu and optional desktop shortcuts, and registers a standard uninstaller.

Requirements: Windows 10 1809 or later, 64-bit. Earphones or a headset are strongly recommended for the 8D effect; an external speaker gives the best bass response.

## Features

**Playback and library**
- Folder-based library with tag reading (mp3, flac, wav, ogg, m4a, aac, wma), background scanning, live folder watching and instant startup from a local cache
- Search, favorites, recent history, drag and drop of files or folders
- Queue with shuffle, repeat all and repeat one
- Full persistence: volume, window geometry, shuffle and repeat state, output device

**Live audio effects, all on a single NAudio sample chain**
- 8D orbit: an equal-power auto-panner with four rotation speeds (16s, 12s, 8s, 10s loops) and a draggable on-screen orb for manual steering
- Slowed (0.85x) and Nightcore (1.22x) via SoundTouch with authentic pitch shift
- Freeverb reverb, parallel combs plus series allpass, with Plate, Hall, Room and Cave presets
- 10-band graphic equalizer with peaking biquads, four presets, and a 100 Hz low-shelf bass boost up to 12 dB
- AUTO mode reads the track name and applies matching effects
- Effect state survives track changes and can be saved as named Vibe Recipes
- Offline export: render any track with the current effect chain to MP3 or WAV, faster than real time

**Moods**
- Eight curated moods (Chill, Sad, Hype, Dreamy, Love, Night Drive, Workout, Focus) plus Default
- Each mood matches tracks by keyword and BPM window, builds a shuffled queue and applies its effect preset

**Windows integration**
- System Media Transport Controls: hardware media keys and the Windows overlay with title and artwork
- Taskbar thumbnail buttons, system tray icon with playback controls, always-on-top mini player
- Global hotkeys (Ctrl+Alt+P, Ctrl+Alt+N, Ctrl+Alt+B) that work while the app is in the background
- Device-aware guidance: the app reads the form factor of your active output and tells you when an effect will not perform well on it
- Sleep timer with fade-out

**Interface**
- Dark neon theme, custom title bar, no default Windows chrome
- GPU-rendered spectrum visualizer and interactive 8D orb (SkiaSharp, 60 fps)
- Custom sliders, slim scrollbars, cross-fades between screens, click-to-seek progress bars, full keyboard control

## Design system

- Colors: neon `#FF1E3C`, background `#08070C`, cards `#12101A` / `#1B1826`, muted text `#9AA0AA`, thin borders `#322E3E`
- Type: Segoe UI, big bold titles, wide letter spacing on labels
- Motion: hover fades, view cross-fades, animated mood cards

## Stability

Before release the entire codebase went through a structured audit covering the audio pipeline, all services and every view. The pass resolved more than 45 defects, including:

- 3 crash-level faults: a packaging fault that prevented the published executable from starting, an unguarded WinRT initialization, and a cross-thread UI update triggered by file-system events
- 16 runtime faults in the audio pipeline and UI, including thread races in the scanner and reverb, incorrect end-of-track detection, seek buffer flushing, frame-alignment errors in the DSP chain and a system-wide media key conflict
- 14 logic faults, including effect state resetting between tracks, repeat-one blocking manual skips, shuffle never restoring order and settings that were saved but never applied
- 12 interface faults, from unwired transport buttons to keyboard shortcuts swallowing text input
- 8 previously unfinished features completed: sleep timer, recipe saving, export, tray icon, settings page, output device selection, library cache and taskbar button icons

A global exception logger writes to `%LocalAppData%\KLILAX\crash.log` so any future failure is diagnosable.

## Building from source

Prerequisites: .NET 8 SDK on Windows.

```
git clone https://github.com/archnexus707/KLILAX-WIN.git
cd KLILAX-WIN/KlilaxPlayer
dotnet run
```

To produce the self-contained single-file executable:

```
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true --self-contained true
```

Output lands in `bin/Release/net8.0-windows10.0.19041.0/win-x64/publish/`.

To build the installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and compile `installer/KLILAX.iss`. The setup executable is written to `dist/`.

## Project layout

```
KlilaxPlayer/
  Audio/        Effect chain: panner, reverb, equalizer, FFT, SoundTouch integration
  Services/     Player, queue, library, favorites, recipes, moods, SMTC, hotkeys, export
  Views/        Library, Now Playing, Moods, Equalizer, Recipes, Settings
  Controls/     SkiaSharp spectrum visualizer and 8D orb
  Windows/      Mini player
  Themes/       Design tokens and control styles
installer/      Inno Setup script
```

## Technology

.NET 8, WPF, NAudio 2.2, SoundTouch.Net, TagLibSharp, SkiaSharp, CommunityToolkit.Mvvm, Hardcodet.NotifyIcon.Wpf, Inno Setup.

## License

MIT. See [LICENSE](LICENSE).
