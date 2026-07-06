using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using KlilaxPlayer.Models;
using KlilaxPlayer.Services;
using KlilaxPlayer.Views;

namespace KlilaxPlayer;

public partial class MainWindow : Window
{
    private static readonly Bitmap DefaultArt =
        new Bitmap(AssetLoader.Open(new Uri("avares://KLILAX/Assets/logo.png")));

    private GlobalHotkeyService? _hotkeys;
    private TrayIcon? _tray;
    private double _lastVolume = 0.75;
    private string _currentTag = "library";

    public MainWindow()
    {
        InitializeComponent();

        // Custom chrome: react to maximize/restore to swap the caption glyph.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty) ApplyWindowStateChrome();
        };

        // Drag & drop (WPF Drop/DragEnter -> Avalonia attached DragDrop events).
        AddHandler(DragDrop.DropEvent, OnDrop);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);

        Loaded += async (_, _) =>
        {
            var s = ServiceHost.Settings;
            if (!double.IsNaN(s.WindowWidth) && s.WindowWidth > 400) Width = s.WindowWidth;
            if (!double.IsNaN(s.WindowHeight) && s.WindowHeight > 300) Height = s.WindowHeight;
            // NOTE: WPF clamped a saved position against SystemParameters.VirtualScreen*
            // (Windows-only). On Linux we simply restore the saved position if present;
            // the WM keeps it on-screen.
            if (!double.IsNaN(s.WindowLeft) && !double.IsNaN(s.WindowTop))
                Position = new PixelPoint((int)s.WindowLeft, (int)s.WindowTop);

            ShowView("library");
            HookPlayer();
            HookQueue();
            HookSmtc();
            InitTrayIcon();

            VolumeSlider.Value = ServiceHost.Player.Volume = s.Volume;
            _lastVolume = Math.Max(0.05, s.Volume);
            VolumeSlider.ValueChanged += (_, e) =>
            {
                ServiceHost.Player.Volume = (float)e.NewValue;
                ServiceHost.Settings.Volume = (float)e.NewValue;
                if (e.NewValue > 0) _lastVolume = e.NewValue;
                RefreshVolumeIcon();
            };
            RefreshVolumeIcon();
            // Changed fires on FileSystemWatcher threadpool threads — must marshal.
            ServiceHost.Library.Changed += () => Dispatcher.UIThread.Post(UpdateTrackCount);
            UpdateTrackCount();

            ServiceHost.Favorites.Changed += () => Dispatcher.UIThread.Post(() =>
            {
                if (_currentTag == "favorites") ShowView("favorites");
            });
            ServiceHost.Recent.Changed += () => Dispatcher.UIThread.Post(() =>
            {
                if (_currentTag == "recent") ShowView("recent");
            });
            ServiceHost.Queue.Changed += () => Dispatcher.UIThread.Post(RefreshTransportState);
            RefreshTransportState();

            _hotkeys = new GlobalHotkeyService(this);
            try { _hotkeys.Register(); } catch { }

            WarnIfNoAudioDevice(startup: true);
            ShowAudioTipOnce();

            // The cache gives an instant library; a background rescan refreshes tags/art.
            var folders = s.MusicFolders.Where(Directory.Exists).ToArray();
            if (folders.Length > 0)
            {
                ServiceHost.Library.Watch(folders);
                if (ServiceHost.Library.All.Count == 0)
                    await ServiceHost.Library.ScanFoldersAsync(folders);
                else
                    _ = ServiceHost.Library.ScanFoldersAsync(folders);
            }
        };

        Closing += (_, _) =>
        {
            try
            {
                var s = ServiceHost.Settings;
                // Save the normal-state bounds, not the maximized ones.
                if (WindowState == WindowState.Normal)
                {
                    s.WindowWidth = Width; s.WindowHeight = Height;
                    s.WindowLeft = Position.X; s.WindowTop = Position.Y;
                }
                s.Save();
            }
            catch { }
            _tray?.Dispose();
            _hotkeys?.Dispose();
            ServiceHost.SystemMedia?.Dispose();
            ServiceHost.Player.Dispose();
            ServiceHost.Library.StopWatching();
        };
    }

    private void ApplyWindowStateChrome()
    {
        // Shell is opaque edge-to-edge; only the caption glyph/tooltip changes.
        MaxBtn.Content = WindowState == WindowState.Maximized ? "❐" : "☐";
        ToolTip.SetTip(MaxBtn, WindowState == WindowState.Maximized ? "Restore" : "Maximize");
    }

    // ============ Tray icon (Avalonia TrayIcon, replaces Hardcodet WPF tray) ============
    private void InitTrayIcon()
    {
        try
        {
            var menu = new NativeMenu();

            var open = new NativeMenuItem("Show KLILAX");
            open.Click += (_, _) => RestoreFromTray();
            var play = new NativeMenuItem("Play / Pause");
            play.Click += (_, _) => { if (ServiceHost.Player.Current != null) ServiceHost.Player.TogglePlayPause(); };
            var next = new NativeMenuItem("Next");
            next.Click += (_, _) => { var t = ServiceHost.Queue.Next(userInitiated: true); if (t != null) ServiceHost.Player.Play(t); };
            var prev = new NativeMenuItem("Previous");
            prev.Click += (_, _) => { var t = ServiceHost.Queue.Previous(); if (t != null) ServiceHost.Player.Play(t); };
            var exit = new NativeMenuItem("Exit");
            exit.Click += (_, _) => Close();

            menu.Items.Add(open);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(play);
            menu.Items.Add(next);
            menu.Items.Add(prev);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exit);

            _tray = new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://KLILAX/Assets/logo.png"))),
                ToolTipText = "KLILAX Player",
                Menu = menu,
                IsVisible = true
            };
            _tray.Clicked += (_, _) => RestoreFromTray();

            if (Application.Current != null)
                TrayIcon.SetIcons(Application.Current, new TrayIcons { _tray });
        }
        catch { /* tray is a convenience — never fatal */ }
    }

    private void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void WarnIfNoAudioDevice(bool startup)
    {
        // Linux always reports an available sink, so this is effectively a no-op.
        // MessageBox has no Avalonia equivalent here; surface it in the status text.
        if (PlayerService.HasActiveAudioDevice()) return;
        StatusText.Text = "No audio output device detected";
        // TODO: optional ContentDialog with the earphones/8D recommendation.
    }

    private void ShowAudioTipOnce()
    {
        // One-time recommendation (first launch only) — never repeated.
        // WPF showed a MessageBox; there is no drop-in Avalonia equivalent, so we
        // just record that the tip was "shown". TODO: surface as a toast/ContentDialog.
        if (ServiceHost.Settings.AudioTipShown || !PlayerService.HasActiveAudioDevice()) return;
        ServiceHost.Settings.AudioTipShown = true;
        ServiceHost.Settings.Save();
    }

    private void HookPlayer()
    {
        var p = ServiceHost.Player;
        p.PlaybackFailed += _ => Dispatcher.UIThread.Post(() =>
        {
            if (!PlayerService.HasActiveAudioDevice()) WarnIfNoAudioDevice(startup: false);
            else StatusText.Text = "Playback failed — try another output in Settings → Audio Output";
        });
        p.TrackChanged += () => Dispatcher.UIThread.Post(RefreshNowPlaying);
        p.PlaybackStateChanged += () => Dispatcher.UIThread.Post(RefreshPlayPauseIcon);
        p.PositionChanged += () => Dispatcher.UIThread.Post(RefreshSeek);
        p.Ended += () => Dispatcher.UIThread.Post(() =>
        {
            var t = ServiceHost.Queue.Next();
            if (t != null) p.Play(t);
        });

        PlayPauseBtn.Click += (_, _) =>
        {
            if (p.Current == null) return;
            p.TogglePlayPause();
        };
    }

    private void HookQueue()
    {
        ServiceHost.Player.TrackChanged += () =>
        {
            var t = ServiceHost.Player.Current;
            if (t != null) ServiceHost.Recent.Push(t.Id);
        };
    }

    private void HookSmtc()
    {
        var p = ServiceHost.Player;
        p.TrackChanged += () => Dispatcher.UIThread.Post(() =>
            ServiceHost.SystemMedia?.UpdateNowPlaying(p.Current, p.IsPlaying));
        p.PlaybackStateChanged += () => Dispatcher.UIThread.Post(() =>
            ServiceHost.SystemMedia?.UpdatePlaybackState(p.IsPlaying));
    }

    private void RefreshNowPlaying()
    {
        var t = ServiceHost.Player.Current;
        if (t == null)
        {
            NowTitle.Text = "Nothing playing";
            NowArtist.Text = "Pick a track to begin";
            NowArt.Source = DefaultArt;
        }
        else
        {
            NowTitle.Text = t.Title;
            NowArtist.Text = t.Artist;
            NowArt.Source = t.Art ?? DefaultArt;
        }
        RefreshPlayPauseIcon();
        RefreshSeek();
    }

    private void RefreshPlayPauseIcon()
    {
        var playing = ServiceHost.Player.IsPlaying;
        PlayPauseBtn.Content = playing ? "⏸" : "▶"; // ⏸ / ▶
        ToolTip.SetTip(PlayPauseBtn, playing ? "Pause" : "Play");
    }

    private void RefreshTransportState()
    {
        var neon = FindBrush("Neon");
        var white = FindBrush("White");
        ShuffleBtnMain.Foreground = ServiceHost.Queue.Shuffle ? neon : white;
        RepeatBtnMain.Foreground = ServiceHost.Queue.Repeat == RepeatMode.Off ? white : neon;
        // Mapping has a single repeat glyph (↻/↻); differentiate by colour + tooltip.
        RepeatBtnMain.Content = "↻";
        ToolTip.SetTip(RepeatBtnMain, ServiceHost.Queue.Repeat switch
        {
            RepeatMode.All => "Repeat: all",
            RepeatMode.One => "Repeat: one",
            _ => "Repeat: off"
        });
    }

    private IBrush? FindBrush(string key) =>
        this.TryFindResource(key, out var res) ? res as IBrush : null;

    private void RefreshSeek()
    {
        var p = ServiceHost.Player;
        TimeCur.Text = Format(p.Position);
        TimeDur.Text = Format(p.Duration);
        var pct = p.Duration.TotalSeconds > 0 ? p.Position.TotalSeconds / p.Duration.TotalSeconds : 0;
        var trackWidth = SeekTrack.Bounds.Width;
        if (trackWidth > 0)
            SeekFill.Width = Math.Max(0, trackWidth * pct);
    }

    private static string Format(TimeSpan ts) =>
        ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";

    private void UpdateTrackCount()
    {
        var n = ServiceHost.Library.All.Count;
        StatusText.Text = $"{n} track{(n == 1 ? "" : "s")}";
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Never hijack keys while the user is typing (search box etc.)
        if (e.Source is TextBox) { base.OnKeyDown(e); return; }

        var p = ServiceHost.Player;
        switch (e.Key)
        {
            case Key.Space:
                if (p.Current != null) { p.TogglePlayPause(); e.Handled = true; }
                break;
            case Key.Right:
                p.Seek(p.Position + TimeSpan.FromSeconds(5)); e.Handled = true; break;
            case Key.Left:
                p.Seek(p.Position - TimeSpan.FromSeconds(5)); e.Handled = true; break;
            case Key.Up:
                VolumeSlider.Value = Math.Min(1, VolumeSlider.Value + 0.05); e.Handled = true; break;
            case Key.Down:
                VolumeSlider.Value = Math.Max(0, VolumeSlider.Value - 0.05); e.Handled = true; break;
            case Key.S:
                ServiceHost.Queue.ToggleShuffle(); e.Handled = true; break;
            case Key.R:
                ServiceHost.Queue.CycleRepeat(); e.Handled = true; break;
            case Key.F:
                if (p.Current != null) { ServiceHost.Favorites.Toggle(p.Current.Id); e.Handled = true; }
                break;
            case Key.M:
                ToggleMute(); e.Handled = true; break;
        }
        if (!e.Handled) base.OnKeyDown(e);
    }

    private void ToggleMute()
    {
        if (VolumeSlider.Value > 0)
        {
            _lastVolume = VolumeSlider.Value;
            VolumeSlider.Value = 0;
        }
        else
        {
            VolumeSlider.Value = _lastVolume > 0 ? _lastVolume : 0.75;
        }
    }

    // ============ Bottom-bar transport ============
    private void Shuffle_Click(object? sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.ToggleShuffle();
        RefreshTransportState();
    }
    private void Prev_Click(object? sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Queue.Previous();
        if (t != null) ServiceHost.Player.Play(t);
    }
    private void Next_Click(object? sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Queue.Next(userInitiated: true);
        if (t != null) ServiceHost.Player.Play(t);
    }
    private void Repeat_Click(object? sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.CycleRepeat();
        RefreshTransportState();
    }
    private void Mute_Click(object? sender, RoutedEventArgs e) => ToggleMute();

    private void RefreshVolumeIcon()
    {
        // Mapping supplies Volume 🔊 and Mute 🔇.
        var v = VolumeSlider.Value;
        VolumeBtn.Content = v <= 0 ? "\U0001F507" : "\U0001F50A";
        ToolTip.SetTip(VolumeBtn, v <= 0 ? "Unmute" : "Mute");
    }

    private void SeekTrack_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var p = ServiceHost.Player;
        var trackWidth = SeekTrack.Bounds.Width;
        if (p.Duration.TotalSeconds <= 0 || trackWidth <= 0) return;
        var fraction = Math.Clamp(e.GetPosition(SeekTrack).X / trackWidth, 0, 1);
        p.Seek(TimeSpan.FromSeconds(p.Duration.TotalSeconds * fraction));
    }

    // ============ Drag & Drop ============
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        var dropped = e.Data.GetFiles();
        if (dropped == null) return;

        var files = new List<string>();
        var folders = new List<string>();
        foreach (var item in dropped)
        {
            var path = item.Path.LocalPath;
            if (string.IsNullOrEmpty(path)) continue;
            if (Directory.Exists(path)) folders.Add(path);
            else if (File.Exists(path)) files.Add(path);
        }
        if (folders.Count > 0)
        {
            foreach (var f in folders)
                if (!ServiceHost.Settings.MusicFolders.Contains(f))
                    ServiceHost.Settings.MusicFolders.Add(f);
            ServiceHost.Settings.Save();
            await ServiceHost.Library.ScanFoldersAsync(ServiceHost.Settings.MusicFolders);
            ServiceHost.Library.Watch(ServiceHost.Settings.MusicFolders);
        }
        if (files.Count > 0)
        {
            // Ad-hoc: play the first dropped file (still respects existing library)
            var first = files.First();
            try
            {
                using var f = TagLib.File.Create(first);
                var track = new Track
                {
                    Id = Track.BuildId(first),
                    Path = first,
                    Title = string.IsNullOrWhiteSpace(f.Tag.Title) ? Path.GetFileNameWithoutExtension(first) : f.Tag.Title,
                    Artist = string.IsNullOrWhiteSpace(f.Tag.FirstPerformer) ? "unknown" : f.Tag.FirstPerformer,
                    Album = f.Tag.Album ?? "",
                    Duration = f.Properties?.Duration ?? TimeSpan.Zero,
                    ArtBytes = f.Tag.Pictures?.FirstOrDefault()?.Data?.Data
                };
                ServiceHost.Player.Play(track);
            }
            catch { }
        }
    }

    // ============ Title bar ============
    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        try { BeginMoveDrag(e); } catch { }
    }
    private void Min_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    private KlilaxPlayer.Windows.MiniPlayerWindow? _miniPlayer;
    private void MiniPlayer_Click(object? sender, RoutedEventArgs e)
    {
        if (_miniPlayer != null && _miniPlayer.IsVisible) { _miniPlayer.Activate(); return; }
        _miniPlayer = new KlilaxPlayer.Windows.MiniPlayerWindow();
        _miniPlayer.Show();
        Hide();
        _miniPlayer.Closed += (_, _) => { _miniPlayer = null; Show(); Activate(); };
    }
    private void OpenNP_Click(object? sender, RoutedEventArgs e) => ShowView("nowplaying");

    // ============ Sidebar / view routing ============
    private void Nav_Checked(object? sender, RoutedEventArgs e)
    {
        // IsCheckedChanged fires for both check and uncheck; act only on the newly checked one.
        if (sender is RadioButton { IsChecked: true } rb && rb.Tag is string tag) ShowView(tag);
    }
    public void ShowView(string tag)
    {
        if (ViewContent == null) return;
        _currentTag = tag;
        UserControl? view = tag switch
        {
            "library" => BuildLibrary(),
            "moods" => BuildMoods(),
            "favorites" => BuildFavorites(),
            "recent" => BuildRecent(),
            "equalizer" => new EqualizerView(),
            "recipes" => BuildRecipes(),
            "settings" => new SettingsView(),
            "nowplaying" => BuildNowPlaying(),
            _ => new EmptyView("KLILAX", "Nothing to see yet.")
        };
        // NOTE: WPF played an opacity fade-in (DoubleAnimation) on each view swap.
        // Dropped here to keep the port simple; the content still swaps instantly.
        ViewContent.Content = view;
    }

    private LibraryView BuildLibrary()
    {
        var v = new LibraryView();
        v.MoodsClicked += () => ShowView("moods");
        v.PlayRequested += t => PlayFromLibrary(t);
        return v;
    }
    private MoodsView BuildMoods()
    {
        var v = new MoodsView();
        v.LibraryClicked += () => ShowView("library");
        return v;
    }
    private UserControl BuildFavorites()
    {
        var favIds = ServiceHost.Favorites.All();
        var tracks = favIds.Select(id => ServiceHost.Library.Find(id))
                           .Where(t => t != null).Cast<Track>().ToArray();
        if (tracks.Length == 0) return new EmptyView("Favorites", "Heart a track to add it here.");
        var v = new LibraryView();
        v.SetOverride("FAVORITES", $"{tracks.Length} tracks", tracks);
        v.PlayRequested += t => PlayFromCollection(tracks, t);
        return v;
    }
    private UserControl BuildRecent()
    {
        var ids = ServiceHost.Recent.All();
        var tracks = ids.Select(id => ServiceHost.Library.Find(id))
                        .Where(t => t != null).Cast<Track>().ToArray();
        if (tracks.Length == 0) return new EmptyView("Recent", "Play something to see history here.");
        var v = new LibraryView();
        v.SetOverride("RECENT", $"{tracks.Length} tracks", tracks);
        v.PlayRequested += t => PlayFromCollection(tracks, t);
        return v;
    }
    private NowPlayingView BuildNowPlaying()
    {
        var v = new NowPlayingView();
        v.Collapsed += () => ShowView("library");
        return v;
    }
    private UserControl BuildRecipes()
    {
        var recipes = ServiceHost.Recipes.All();
        if (recipes.Count == 0)
            return new EmptyView("Vibe Recipes", "Save the current effect combo from Now Playing.");
        return new RecipesView();
    }
    private void PlayFromLibrary(Track t) => PlayFromCollection(ServiceHost.Library.All, t);
    private void PlayFromCollection(IReadOnlyList<Track> collection, Track t)
    {
        ServiceHost.Queue.SetQueue(collection, t);
        ServiceHost.Player.Play(t);
    }
}
