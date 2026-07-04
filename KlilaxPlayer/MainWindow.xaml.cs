using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Hardcodet.Wpf.TaskbarNotification;
using KlilaxPlayer.Models;
using KlilaxPlayer.Services;
using KlilaxPlayer.Views;

namespace KlilaxPlayer;

public partial class MainWindow : Window
{
    private static readonly ImageSource DefaultArt =
        new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));

    private GlobalHotkeyService? _hotkeys;
    private TaskbarIcon? _tray;
    private double _lastVolume = 0.75;
    private string _currentTag = "library";

    public MainWindow()
    {
        InitializeComponent();

        // Keep a maximized chromeless window off the taskbar.
        MaxHeight = SystemParameters.WorkArea.Height + 16;
        StateChanged += (_, _) => ApplyWindowStateChrome();

        Loaded += async (_, _) =>
        {
            var s = ServiceHost.Settings;
            if (!double.IsNaN(s.WindowWidth) && s.WindowWidth > 400) Width = s.WindowWidth;
            if (!double.IsNaN(s.WindowHeight) && s.WindowHeight > 300) Height = s.WindowHeight;
            // Clamp so a saved position on an unplugged monitor can't restore off-screen.
            if (!double.IsNaN(s.WindowLeft))
                Left = Math.Clamp(s.WindowLeft, SystemParameters.VirtualScreenLeft,
                    SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 200);
            if (!double.IsNaN(s.WindowTop))
                Top = Math.Clamp(s.WindowTop, SystemParameters.VirtualScreenTop,
                    SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 200);

            ShowView("library");
            HookPlayer();
            HookQueue();
            HookSmtc();
            InitThumbButtons();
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
            ServiceHost.Library.Changed += () => Dispatcher.BeginInvoke(UpdateTrackCount);
            UpdateTrackCount();
            // Preview + focus guard: shortcuts must not fire (or eat keys) while typing in a TextBox.
            PreviewKeyDown += OnKeyDown;

            ServiceHost.Favorites.Changed += () => Dispatcher.BeginInvoke(() =>
            {
                if (_currentTag == "favorites") ShowView("favorites");
            });
            ServiceHost.Recent.Changed += () => Dispatcher.BeginInvoke(() =>
            {
                if (_currentTag == "recent") ShowView("recent");
            });
            ServiceHost.Queue.Changed += () => Dispatcher.BeginInvoke(RefreshTransportState);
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
                var bounds = WindowState == WindowState.Normal
                    ? new Rect(Left, Top, ActualWidth, ActualHeight)
                    : RestoreBounds;
                s.WindowWidth = bounds.Width; s.WindowHeight = bounds.Height;
                s.WindowLeft = bounds.Left; s.WindowTop = bounds.Top;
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
        // Shell is opaque edge-to-edge; only the caption glyph changes.
        MaxBtn.Content = WindowState == WindowState.Maximized ? "" : "";
        MaxBtn.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
    }

    // ============ Tray icon ============
    private void InitTrayIcon()
    {
        try
        {
            var menu = new ContextMenu();
            var open = new MenuItem { Header = "Show KLILAX" };
            open.Click += (_, _) => RestoreFromTray();
            var play = new MenuItem { Header = "Play / Pause" };
            play.Click += (_, _) => { if (ServiceHost.Player.Current != null) ServiceHost.Player.TogglePlayPause(); };
            var next = new MenuItem { Header = "Next" };
            next.Click += (_, _) => { var t = ServiceHost.Queue.Next(userInitiated: true); if (t != null) ServiceHost.Player.Play(t); };
            var prev = new MenuItem { Header = "Previous" };
            prev.Click += (_, _) => { var t = ServiceHost.Queue.Previous(); if (t != null) ServiceHost.Player.Play(t); };
            var exit = new MenuItem { Header = "Exit" };
            exit.Click += (_, _) => Close();
            menu.Items.Add(open);
            menu.Items.Add(new Separator());
            menu.Items.Add(play);
            menu.Items.Add(next);
            menu.Items.Add(prev);
            menu.Items.Add(new Separator());
            menu.Items.Add(exit);

            _tray = new TaskbarIcon
            {
                ToolTipText = "KLILAX Player",
                IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/klilax.ico")),
                ContextMenu = menu
            };
            _tray.TrayLeftMouseUp += (_, _) => RestoreFromTray();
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
        if (PlayerService.HasActiveAudioDevice()) return;
        StatusText.Text = "No audio output device detected";
        MessageBox.Show(this,
            "No audio output device was detected on this PC.\n\n" +
            "KLILAX is a music player — earphones, a headset, or an external speaker " +
            "is highly recommended for the intended experience (earphones/headset " +
            "especially, for the 8D orbit effect).\n\n" +
            "Connect one, then pick it under Settings → Audio Output.",
            "KLILAX — audio device needed",
            MessageBoxButton.OK,
            startup ? MessageBoxImage.Warning : MessageBoxImage.Error);
    }

    private void ShowAudioTipOnce()
    {
        // One-time recommendation (first launch only) — never repeated.
        if (ServiceHost.Settings.AudioTipShown || !PlayerService.HasActiveAudioDevice()) return;
        ServiceHost.Settings.AudioTipShown = true;
        ServiceHost.Settings.Save();
        MessageBox.Show(this,
            "Tip for the best KLILAX experience:\n\n" +
            "Use earphones, a headset, or an external speaker — highly recommended.\n\n" +
            "• Earphones / headset: the 8D orbit effect only truly works in stereo on your ears.\n" +
            "• External speaker: much fuller bass boost and reverb than built-in laptop speakers.\n\n" +
            "You can pick your output device any time under Settings → Audio Output.",
            "KLILAX — recommended setup",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void HookPlayer()
    {
        var p = ServiceHost.Player;
        p.PlaybackFailed += _ => Dispatcher.Invoke(() =>
        {
            if (!PlayerService.HasActiveAudioDevice()) WarnIfNoAudioDevice(startup: false);
            else StatusText.Text = "Playback failed — try another output in Settings → Audio Output";
        });
        p.TrackChanged += () => Dispatcher.Invoke(RefreshNowPlaying);
        p.PlaybackStateChanged += () => Dispatcher.Invoke(RefreshPlayPauseIcon);
        p.PositionChanged += () => Dispatcher.Invoke(RefreshSeek);
        p.Ended += () => Dispatcher.Invoke(() =>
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
        p.TrackChanged += () => Dispatcher.Invoke(() =>
            ServiceHost.SystemMedia?.UpdateNowPlaying(p.Current, p.IsPlaying));
        p.PlaybackStateChanged += () => Dispatcher.Invoke(() =>
            ServiceHost.SystemMedia?.UpdatePlaybackState(p.IsPlaying));
    }

    // ============ Taskbar thumb button icons ============
    private void InitThumbButtons()
    {
        try
        {
            ThumbPrevBtn.ImageSource = GlyphIcon("");
            ThumbPlayBtn.ImageSource = GlyphIcon("");
            ThumbNextBtn.ImageSource = GlyphIcon("");
        }
        catch { }
    }

    private static ImageSource GlyphIcon(string glyph)
    {
        var text = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe MDL2 Assets"), 32, Brushes.White, 1.25);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawText(text, new Point((48 - text.Width) / 2, (48 - text.Height) / 2));
        var rtb = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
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
        PlayPauseBtn.Content = playing ? "" : "";
        PlayPauseBtn.ToolTip = playing ? "Pause" : "Play";
        try { ThumbPlayBtn.ImageSource = GlyphIcon(playing ? "" : ""); } catch { }
    }

    private void RefreshTransportState()
    {
        var neon = (Brush)Application.Current.Resources["Neon"];
        var white = (Brush)Application.Current.Resources["White"];
        ShuffleBtnMain.Foreground = ServiceHost.Queue.Shuffle ? neon : white;
        RepeatBtnMain.Foreground = ServiceHost.Queue.Repeat == RepeatMode.Off ? white : neon;
        RepeatBtnMain.Content = ServiceHost.Queue.Repeat == RepeatMode.One ? "" : "";
        RepeatBtnMain.ToolTip = ServiceHost.Queue.Repeat switch
        {
            RepeatMode.All => "Repeat: all",
            RepeatMode.One => "Repeat: one",
            _ => "Repeat: off"
        };
    }

    private void RefreshSeek()
    {
        var p = ServiceHost.Player;
        TimeCur.Text = Format(p.Position);
        TimeDur.Text = Format(p.Duration);
        var pct = p.Duration.TotalSeconds > 0 ? p.Position.TotalSeconds / p.Duration.TotalSeconds : 0;
        if (SeekFill.Parent is FrameworkElement parent && parent.ActualWidth > 0)
        {
            SeekFill.Width = Math.Max(0, parent.ActualWidth * pct);
        }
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

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // Never hijack keys while the user is typing (search box etc.)
        if (Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox) return;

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
    private void Shuffle_Click(object sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.ToggleShuffle();
        RefreshTransportState();
    }
    private void Prev_Click(object sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Queue.Previous();
        if (t != null) ServiceHost.Player.Play(t);
    }
    private void Next_Click(object sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Queue.Next(userInitiated: true);
        if (t != null) ServiceHost.Player.Play(t);
    }
    private void Repeat_Click(object sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.CycleRepeat();
        RefreshTransportState();
    }
    private void Mute_Click(object sender, RoutedEventArgs e) => ToggleMute();

    private void RefreshVolumeIcon()
    {
        var v = VolumeSlider.Value;
        VolumeBtn.Content = v <= 0 ? ""
            : v < 0.34 ? ""
            : v < 0.67 ? ""
            : "";
        VolumeBtn.ToolTip = v <= 0 ? "Unmute" : "Mute";
    }

    private void SeekTrack_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var p = ServiceHost.Player;
        if (p.Duration.TotalSeconds <= 0 || SeekTrack.ActualWidth <= 0) return;
        var pct = Math.Clamp(e.GetPosition(SeekTrack).X / SeekTrack.ActualWidth, 0, 1);
        p.Seek(TimeSpan.FromSeconds(p.Duration.TotalSeconds * pct));
    }

    // ============ Drag & Drop ============
    private void Window_DragEnter(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = (string[])e.Data.GetData(DataFormats.FileDrop)!;
        var files = new List<string>();
        var folders = new List<string>();
        foreach (var p in items)
        {
            if (Directory.Exists(p)) folders.Add(p);
            else if (File.Exists(p)) files.Add(p);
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
    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        try { DragMove(); } catch { }
    }
    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private KlilaxPlayer.Windows.MiniPlayerWindow? _miniPlayer;
    private void MiniPlayer_Click(object sender, RoutedEventArgs e)
    {
        if (_miniPlayer != null && _miniPlayer.IsVisible) { _miniPlayer.Activate(); return; }
        _miniPlayer = new KlilaxPlayer.Windows.MiniPlayerWindow { Owner = null };
        _miniPlayer.Show();
        Hide();
        _miniPlayer.Closed += (_, _) => { _miniPlayer = null; Show(); Activate(); };
    }
    private void OpenNP_Click(object sender, RoutedEventArgs e) => ShowView("nowplaying");

    // ============ Taskbar thumb buttons ============
    private void ThumbPrev_Click(object sender, EventArgs e)
    {
        var t = ServiceHost.Queue.Previous();
        if (t != null) ServiceHost.Player.Play(t);
    }
    private void ThumbPlay_Click(object sender, EventArgs e)
    {
        if (ServiceHost.Player.Current != null) ServiceHost.Player.TogglePlayPause();
    }
    private void ThumbNext_Click(object sender, EventArgs e)
    {
        var t = ServiceHost.Queue.Next(userInitiated: true);
        if (t != null) ServiceHost.Player.Play(t);
    }

    // ============ Sidebar / view routing ============
    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag) ShowView(tag);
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
        ViewContent.Content = view;
        if (view != null)
        {
            view.Opacity = 0;
            view.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)) { EasingFunction = new QuadraticEase() });
        }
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
