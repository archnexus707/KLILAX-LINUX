# KLILAX, Windows to Debian Linux port

The Linux port lives in this `linux/` folder as a clean Avalonia project. The Windows source in `../KlilaxPlayer/` stays untouched as the reference. Same features, same neon theme, target desktops XFCE, GNOME, KDE Plasma.

## Toolchain (already set up on this machine)
- .NET 8 SDK at `~/.dotnet` (the system dotnet is 6, too old). Build with:
  `export PATH="$HOME/.dotnet:$PATH"; cd linux; dotnet build -c Debug`
- Run: `dotnet bin/Debug/net8.0/KLILAX.dll` (needs `DISPLAY`, X11 session confirmed working).
- Present natively: OpenAL, SDL2, FFmpeg, ALSA, PipeWire. dpkg-deb and fakeroot for the .deb.

## Phase 1, DONE and verified
- Avalonia 11.1.4 project builds clean and launches with zero runtime errors on Debian X11.
- Ported: `KlilaxPlayer.csproj` (net8.0, Avalonia), `Program.cs`, `App.axaml(.cs)` with the crash logger (SpecialFolder.LocalApplicationData maps to ~/.local/share on Linux), `Themes/DesignTokens.axaml` (all colors, brushes, the radial glow), a minimal `MainWindow.axaml` shell, Assets copied.
- Packages already referenced: Avalonia + Desktop + Fluent + Inter font, CommunityToolkit.Mvvm, NAudio.Core, SoundTouch.Net.NAudioSupport.Core, TagLibSharp, Silk.NET.OpenAL.

## Phase 2, UI port (next)
1. `Themes/Controls.axaml`: port the 538 line WPF styles to Avalonia ControlThemes. WPF `Style x:Key + TargetType` becomes `ControlTheme`, applied via `Theme="{StaticResource X}"`. `ControlTemplate.Triggers` (IsMouseOver, IsChecked, IsPressed) become pseudo-classes `:pointerover`, `:checked`, `:pressed` in nested styles. `Effect` DropShadow glows become `BoxShadow` on Border. Slider/ComboBox/ScrollBar templates map to Avalonia part names.
2. Icons: the shell uses Segoe MDL2 Assets glyphs (not on Linux). Bundle a free icon font (Material Symbols or FontAwesome) as an Avalonia resource and remap the glyphs, or replace with Path geometries. Keep the same look.
3. `MainWindow.axaml(.cs)`: custom chrome via `ExtendClientAreaToDecorationsHint` + a custom title bar with manual drag (WPF WindowChrome). Drop `TaskbarItemInfo` thumb buttons (no Linux equivalent, fold into MPRIS). Port drag and drop, nav, transport, seek from the 598 line code-behind.
4. Views (each .xaml + .xaml.cs): Library, NowPlaying, Moods, Equalizer, Recipes, Settings, Empty. Mostly mechanical XAML namespace and binding conversion.
5. Controls: SpectrumVisualizer and OrbEightD use SkiaSharp on a WPF host. In Avalonia, draw via a custom `Control` with `ICustomDrawOperation` exposing the SKCanvas, or Avalonia's native DrawingContext.
6. `MiniPlayerWindow`: small always on top Avalonia window.

## Phase 3, audio engine and system integration
- Replace `AudioFileReader` (Windows codecs) with an FFmpeg backed `ISampleProvider` (decode any format to PCM float, support seek via `-ss` restart, duration via ffprobe, a volume multiply). Keep the whole effect chain: SoundTouch, PannerSampleProvider, FreeverbSampleProvider, EqualizerSampleProvider, FftAnalyser (all portable NAudio.Core sample math, copy as is).
- Replace `WasapiOut`/`WaveOutEvent` in `PlayerService.cs` with an OpenAL streaming output (Silk.NET.OpenAL, buffer queue pulling from the chain). Remove the MMDevice form factor detection or replace the headphone hint with a simpler Linux check.
- `SystemMediaService` (WinRT SMTC) becomes MPRIS over D-Bus (Tmds.DBus), so all three desktop panels show title, art, and transport.
- `GlobalHotkeyService` (RegisterHotKey) becomes X11 XGrabKey.
- Tray: Avalonia `TrayIcon` (StatusNotifierItem, native on KDE and XFCE, needs the AppIndicator extension on GNOME).
- Paths: keep SpecialFolder calls (they already map to XDG on Linux). Fix any literal `\` separators.

## Phase 4, packaging
- `dotnet publish -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true`.
- Build a `.deb` with dpkg-deb: control file (Depends: libc, libopenal1, ffmpeg), a `/usr/share/applications/klilax.desktop` entry and icon so it appears in the XFCE, GNOME, and KDE menus, binary under `/opt/klilax` or `/usr/lib/klilax`, symlink in `/usr/bin`.
- Optionally also an AppImage.

## Files ported so far
`linux/KlilaxPlayer.csproj`, `Program.cs`, `App.axaml`, `App.axaml.cs`, `Themes/DesignTokens.axaml`, `MainWindow.axaml`, `MainWindow.axaml.cs`, `Assets/`.

---

## COMPLETED 5 July 2026

Full WPF to Avalonia port done: builds green (0 errors), launches clean, every view renders, library scan + tags work, and playback works end to end (FFmpeg decode -> effect chain -> pw-cat/ffplay -> system audio, seek advancing). All views audited, zero exceptions.

Deliverable: dist/klilax_1.0.0_amd64.deb (29 MB, self-contained, no .NET needed).
Install: sudo dpkg -i dist/klilax_1.0.0_amd64.deb   Run: klilax

Polish left (non-blocking): neon selection highlight, MPRIS media keys + X11 hotkeys (stubbed), save-vibe name dialog, view cross-fade.
