# KLILAX Player for Linux

<img src="KlilaxPlayer/Assets/logo.png" alt="KLILAX logo" width="96" />

KLILAX is a native Linux music player built around live audio effects. It plays your local library and lets you reshape any track in real time: an 8D spatial orbit, slowed and nightcore speed modes, four reverb rooms, a 10 band equalizer with bass boost, and one tap mood presets that build a matching queue from your own files. Dark neon interface, GPU smooth spectrum, an interactive 8D orb.

This is the Debian and Linux port of the Windows KLILAX, rebuilt with Avalonia UI and .NET 8 so it runs natively on XFCE, GNOME, and KDE Plasma. Same features, same neon theme, no Wine.

## Screenshots

Now Playing, with the live spectrum and the interactive 8D orb:

![Now Playing](screenshots/nowplaying.png)

Moods, one tap vibes that set the effects and shuffle a matching queue:

![Moods](screenshots/moods.png)

The 10 band Equalizer with presets and bass boost:

![Equalizer](screenshots/equalizer.png)

## Features

Playback and library
- Folder based library with tag reading (mp3, flac, wav, ogg, m4a, aac, wma), background scanning, live folder watching, and instant startup from a local cache
- Search, favorites, recent history, drag and drop of files or folders
- Queue with shuffle, repeat all, and repeat one
- Full persistence: volume, window geometry, shuffle and repeat state

Live audio effects, all on one sample chain
- 8D orbit, an equal power auto panner with four speeds and a draggable on screen orb for manual steering
- Slowed and Nightcore via SoundTouch with authentic pitch shift
- Freeverb reverb with Plate, Hall, Room, and Cave presets
- 10 band graphic equalizer with four presets and a low shelf bass boost up to 12 dB
- AUTO mode reads the track name and applies matching effects
- Effect state survives track changes and can be saved as named Vibe Recipes
- Offline export: render any track with the current effect chain to MP3 or WAV, faster than real time

Moods
- Eight curated moods (Chill, Sad, Hype, Dreamy, Love, Night Drive, Workout, Focus) plus Default
- Each mood matches tracks by keyword, builds a shuffled queue, and applies its effect preset

Interface
- Dark neon theme, custom title bar, tray icon, always on top mini player
- Live spectrum visualizer and interactive 8D orb
- Custom sliders, slim scrollbars, click to seek progress bars, full keyboard control

## Install

Download the `.deb` from the Releases page, then:

```
sudo dpkg -i klilax_1.0.0_amd64.deb
```

It only needs ffmpeg on the system (`sudo apt install ffmpeg` if you do not have it). The package places the app in `/opt/klilax`, adds a `klilax` launcher, and registers a menu entry, so KLILAX Player shows up in your applications menu on XFCE, GNOME, and KDE. Drop your music into `~/Music` or add folders from Settings.

Run it from the menu, or from a terminal:

```
klilax
```

## Build from source

Prerequisites: the .NET 8 SDK.

```
git clone https://github.com/archnexus707/KLILAX-LINUX.git
cd KLILAX-LINUX/linux
dotnet run
```

Produce the self contained package:

```
dotnet publish -c Release -r linux-x64 --self-contained true -o publish
```

## How the port works

The `linux/` folder is the Avalonia project; the original Windows source stays in `KlilaxPlayer/` as reference. The UI moved from WPF to Avalonia, keeping the neon theme and the whole layout. The audio engine keeps the entire NAudio effect chain (SoundTouch, the 8D panner, Freeverb, the equalizer, the FFT tap) untouched, and swaps only the platform edges: an ffmpeg based decoder replaces the Windows codecs, and a pipe to PipeWire (pw-cat, with ffplay as a fallback) replaces WASAPI output. The details are in `linux/PORT_STATUS.md`.

## Technology

Avalonia UI, .NET 8, NAudio (core sample math), SoundTouch.Net, TagLibSharp, CommunityToolkit.Mvvm, ffmpeg, PipeWire.

## License

MIT. See [LICENSE](LICENSE).
