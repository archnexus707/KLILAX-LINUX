using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Views;

public partial class NowPlayingView : UserControl
{
    private static readonly Bitmap DefaultArt =
        new Bitmap(AssetLoader.Open(new Uri("avares://KLILAX/Assets/logo.png")));

    private bool _dragging;
    private bool _wiringChips;
    private DispatcherTimer? _hintTimer;

    public event Action? Collapsed;

    public NowPlayingView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ServiceHost.Player.TrackChanged += OnAny;
            ServiceHost.Player.PlaybackStateChanged += OnAny;
            ServiceHost.Player.PositionChanged += OnPos;
            ServiceHost.Favorites.Changed += OnAny;
            ServiceHost.SleepTimer.StateChanged += OnSleepChanged;
            WireChips();
            Refresh();
            RefreshSleepButton();
        };
        Unloaded += (_, _) =>
        {
            ServiceHost.Player.TrackChanged -= OnAny;
            ServiceHost.Player.PlaybackStateChanged -= OnAny;
            ServiceHost.Player.PositionChanged -= OnPos;
            ServiceHost.Favorites.Changed -= OnAny;
            ServiceHost.SleepTimer.StateChanged -= OnSleepChanged;
        };
    }

    private IBrush? Res(string key) => this.FindResource(key) as IBrush;

    private void OnSleepChanged() => Dispatcher.UIThread.Post(RefreshSleepButton);

    private void OnAny() => Dispatcher.UIThread.Post(Refresh);
    private void OnPos() => Dispatcher.UIThread.Post(RefreshSeek);

    private void WireChips()
    {
        // Each chip writes both the live chain (if playing) and the persistent
        // Effects snapshot (so toggles taken while stopped apply to the next Play).
        var fx = ServiceHost.Player.Effects;

        Chip8D.Checked += (_, _) =>
        {
            WithChain(c => c.Panner.Enabled = true);
            fx.EightD = true;
            HintIfNoHeadphones();
        };
        Chip8D.Unchecked += (_, _) => { WithChain(c => c.Panner.Enabled = false); fx.EightD = false; };

        ChipSlow.Checked += (_, _) =>
        {
            if (_wiringChips) return;
            _wiringChips = true;
            ChipNight.IsChecked = false;
            WithChain(c => c.CurrentSpeed = EffectChain.Speed.Slowed);
            fx.Speed = EffectChain.Speed.Slowed;
            _wiringChips = false;
        };
        ChipSlow.Unchecked += (_, _) =>
        {
            WithChain(c =>
            {
                if (c.CurrentSpeed == EffectChain.Speed.Slowed) c.CurrentSpeed = EffectChain.Speed.Normal;
            });
            if (fx.Speed == EffectChain.Speed.Slowed) fx.Speed = EffectChain.Speed.Normal;
        };

        ChipNight.Checked += (_, _) =>
        {
            if (_wiringChips) return;
            _wiringChips = true;
            ChipSlow.IsChecked = false;
            WithChain(c => c.CurrentSpeed = EffectChain.Speed.Nightcore);
            fx.Speed = EffectChain.Speed.Nightcore;
            _wiringChips = false;
        };
        ChipNight.Unchecked += (_, _) =>
        {
            WithChain(c =>
            {
                if (c.CurrentSpeed == EffectChain.Speed.Nightcore) c.CurrentSpeed = EffectChain.Speed.Normal;
            });
            if (fx.Speed == EffectChain.Speed.Nightcore) fx.Speed = EffectChain.Speed.Normal;
        };

        ChipReverb.Checked += (_, _) => { WithChain(c => c.Reverb.Enabled = true); fx.ReverbOn = true; };
        ChipReverb.Unchecked += (_, _) => { WithChain(c => c.Reverb.Enabled = false); fx.ReverbOn = false; };

        ChipAuto.Checked += (_, _) =>
        {
            var t = ServiceHost.Player.Current;
            var c = ServiceHost.Player.Chain;
            if (t != null && c != null)
            {
                c.ApplyAuto(t);
                Chip8D.IsChecked = c.Panner.Enabled;
                ChipReverb.IsChecked = c.Reverb.Enabled;
                ChipSlow.IsChecked = c.CurrentSpeed == EffectChain.Speed.Slowed;
                ChipNight.IsChecked = c.CurrentSpeed == EffectChain.Speed.Nightcore;
            }
        };
    }

    private void WithChain(Action<EffectChain> op)
    {
        var c = ServiceHost.Player.Chain;
        if (c != null) op(c);
    }

    private void Refresh()
    {
        var t = ServiceHost.Player.Current;
        if (t == null)
        {
            TitleText.Text = "Nothing playing";
            ArtistText.Text = "Pick a track";
            AlbumText.Text = "";
            ArtBig.Source = DefaultArt;
            ArtBackdrop.Source = DefaultArt;
        }
        else
        {
            TitleText.Text = t.Title;
            ArtistText.Text = t.Artist;
            AlbumText.Text = t.Album;
            ArtBig.Source = t.Art ?? DefaultArt;
            ArtBackdrop.Source = t.Art ?? DefaultArt;
        }
        PlayBtn.Content = ServiceHost.Player.IsPlaying ? "⏸" : "▶";
        FavBtn.Foreground = (t != null && ServiceHost.Favorites.IsFavorite(t.Id))
            ? Res("Neon")
            : Res("Muted");
        RefreshTransportState();
        RefreshSeek();

        // Reflect current effect state onto chips (without re-triggering handlers)
        var chain = ServiceHost.Player.Chain;
        if (chain != null)
        {
            _wiringChips = true;
            Chip8D.IsChecked = chain.Panner.Enabled;
            ChipReverb.IsChecked = chain.Reverb.Enabled;
            ChipSlow.IsChecked = chain.CurrentSpeed == EffectChain.Speed.Slowed;
            ChipNight.IsChecked = chain.CurrentSpeed == EffectChain.Speed.Nightcore;
            _wiringChips = false;
        }
        SyncFineControls();
    }

    private void SyncFineControls()
    {
        var chain = ServiceHost.Player.Chain;
        var fx = ServiceHost.Player.Effects;
        var panSpeed = chain?.Panner.Speed ?? fx.PanSpeed;
        var room = chain?.Reverb.CurrentRoom ?? fx.ReverbRoom;
        var bass = chain?.Eq.BassBoostDb ?? fx.BassBoostDb;

        _wiringChips = true;
        PanSlow.IsChecked = panSpeed == PannerSampleProvider.PanSpeed.Slow;
        PanMed.IsChecked = panSpeed == PannerSampleProvider.PanSpeed.Med;
        PanFast.IsChecked = panSpeed == PannerSampleProvider.PanSpeed.Fast;
        PanDrive.IsChecked = panSpeed == PannerSampleProvider.PanSpeed.NightDrive;
        RoomPlate.IsChecked = room == FreeverbSampleProvider.Room.Plate;
        RoomHall.IsChecked = room == FreeverbSampleProvider.Room.Hall;
        RoomRoom.IsChecked = room == FreeverbSampleProvider.Room.Room;
        RoomCave.IsChecked = room == FreeverbSampleProvider.Room.Cave;
        BassSlider.Value = bass;
        BassValueText.Text = $"{(int)bass} dB";
        _wiringChips = false;
    }

    private void PanSpeed_Click(object? sender, RoutedEventArgs e)
    {
        if (_wiringChips || sender is not ToggleButton tb
            || tb.Tag is not string tag
            || !Enum.TryParse<PannerSampleProvider.PanSpeed>(tag, out var speed)) return;

        WithChain(c => { c.Panner.Speed = speed; c.Panner.Enabled = true; });
        var fx = ServiceHost.Player.Effects;
        fx.PanSpeed = speed;
        fx.EightD = true;
        _wiringChips = true;
        Chip8D.IsChecked = true; // picking an orbit speed implies 8D on
        _wiringChips = false;
        SyncFineControls();
        HintIfNoHeadphones();
    }

    /// <summary>Device-aware guidance: warn (non-blocking) when 8D is enabled on
    /// an output that can't deliver it — speakers mix both channels into both ears.</summary>
    private void HintIfNoHeadphones()
    {
        if (ServiceHost.Player.Effects.EightD && PlayerService.CurrentOutputIsHeadphones() == false)
            ShowHint("Heads up: your current output looks like speakers. 8D needs earphones, a headset or earbuds to orbit around your head — on speakers it only leans left/right.");
    }

    private void ShowHint(string msg)
    {
        // Simplified from the WPF opacity DoubleAnimation: show the hint, then auto-hide
        // after a few seconds via a one-shot dispatcher timer. // TODO fade animation
        EffectHint.Text = msg;
        EffectHint.Opacity = 1;
        EffectHint.IsVisible = true;
        _hintTimer?.Stop();
        _hintTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6.7) };
        _hintTimer.Tick += (_, _) =>
        {
            _hintTimer?.Stop();
            EffectHint.IsVisible = false;
        };
        _hintTimer.Start();
    }

    private void Room_Click(object? sender, RoutedEventArgs e)
    {
        if (_wiringChips || sender is not ToggleButton tb
            || tb.Tag is not string tag
            || !Enum.TryParse<FreeverbSampleProvider.Room>(tag, out var room)) return;

        WithChain(c => { c.Reverb.SetRoom(room); c.Reverb.Enabled = true; });
        var fx = ServiceHost.Player.Effects;
        fx.ReverbRoom = room;
        fx.ReverbOn = true;
        _wiringChips = true;
        ChipReverb.IsChecked = true; // picking a room implies reverb on
        _wiringChips = false;
        SyncFineControls();
    }

    private void Bass_ValueChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (BassValueText == null) return; // fires during XAML load
        BassValueText.Text = $"{(int)e.NewValue} dB";
        if (_wiringChips) return;
        ServiceHost.Player.Chain?.Eq.SetBassBoost((float)e.NewValue);
        ServiceHost.Player.Effects.BassBoostDb = (float)e.NewValue;
    }

    private void RefreshSeek()
    {
        if (_dragging) return;
        var p = ServiceHost.Player;
        TimeCur.Text = Fmt(p.Position);
        TimeDur.Text = Fmt(p.Duration);
        SeekBar.Maximum = Math.Max(1, p.Duration.TotalSeconds);
        SeekBar.Value = p.Position.TotalSeconds;
    }

    private static string Fmt(TimeSpan ts) =>
        ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";

    // Avalonia Slider has no Thumb.DragStarted/DragCompleted/PreviewMouseUp; use pointer
    // press/release to detect scrubbing and commit the seek on release (covers both a
    // thumb drag and a plain click on the track).
    private void SeekBar_PointerPressed(object? sender, PointerPressedEventArgs e) => _dragging = true;

    private void SeekBar_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _dragging = false;
        ServiceHost.Player.Seek(TimeSpan.FromSeconds(SeekBar.Value));
    }

    private void Collapse_Click(object? sender, RoutedEventArgs e) => Collapsed?.Invoke();
    private void PlayPause_Click(object? sender, RoutedEventArgs e) => ServiceHost.Player.TogglePlayPause();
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
    private void Shuffle_Click(object? sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.ToggleShuffle();
        RefreshTransportState();
    }
    private void Repeat_Click(object? sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.CycleRepeat();
        RefreshTransportState();
    }

    private void RefreshTransportState()
    {
        var neon = Res("Neon");
        var white = Res("White");
        ShuffleBtn.Foreground = ServiceHost.Queue.Shuffle ? neon : white;
        RepeatBtn.Foreground = ServiceHost.Queue.Repeat == RepeatMode.Off ? white : neon;
        RepeatBtn.Content = ServiceHost.Queue.Repeat == RepeatMode.One ? "↻1" : "↻";
    }

    private void Fav_Click(object? sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Player.Current;
        if (t != null) ServiceHost.Favorites.Toggle(t.Id);
    }

    // ============ Sleep timer ============
    private void Sleep_Click(object? sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var minutes in new[] { 15, 30, 60, 90 })
        {
            var mi = new MenuItem { Header = $"{minutes} minutes" };
            var m = minutes;
            mi.Click += (_, _) => ServiceHost.SleepTimer.Set(TimeSpan.FromMinutes(m));
            menu.Items.Add(mi);
        }
        if (ServiceHost.SleepTimer.IsActive)
        {
            menu.Items.Add(new Separator());
            var cancel = new MenuItem { Header = "Cancel timer" };
            cancel.Click += (_, _) => ServiceHost.SleepTimer.Cancel();
            menu.Items.Add(cancel);
        }
        menu.PlacementTarget = SleepBtn;
        menu.Open(SleepBtn);
    }

    private void RefreshSleepButton()
    {
        SleepBtn.Content = ServiceHost.SleepTimer.IsActive
            ? $"TIMER {Math.Ceiling(ServiceHost.SleepTimer.Remaining.TotalMinutes)}m"
            : "TIMER";
    }

    // ============ Save Vibe recipe ============
    private void SaveVibe_Click(object? sender, RoutedEventArgs e)
    {
        var chain = ServiceHost.Player.Chain;
        if (chain == null)
        {
            // TODO dialog: was MessageBox "Play a track first, then save its effect combo."
            return;
        }
        // TODO input dialog: WPF popped a modal text prompt for the recipe name.
        // Avalonia has no built-in input box; use an auto-generated name for now.
        var name = $"Vibe {DateTime.Now:HH.mm.ss}";
        ServiceHost.Recipes.Save(RecipesService.Capture(name, chain));
    }

    // ============ Export ============
    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        var track = ServiceHost.Player.Current;
        var chain = ServiceHost.Player.Chain;
        if (track == null || chain == null)
        {
            // TODO dialog: was MessageBox "Play a track first, then export it with the current effects."
            return;
        }

        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export with effects",
            SuggestedFileName = $"{track.Title} (KLILAX)",
            DefaultExtension = "mp3",
            FileTypeChoices = new[]
            {
                new FilePickerFileType("MP3 audio") { Patterns = new[] { "*.mp3" } },
                new FilePickerFileType("WAV audio") { Patterns = new[] { "*.wav" } }
            }
        });
        if (file == null) return;
        var path = file.Path.LocalPath;

        ExportBtn.IsEnabled = false;
        try
        {
            var progress = new Progress<ExportProgress>(p =>
                ExportBtn.Content = p.Percent >= 1 ? "EXPORT" : $"{(int)(p.Percent * 100)}%");
            await ExportService.ExportAsync(track, path, chain, progress);
            ExportBtn.Content = "EXPORT";
            // TODO dialog: was MessageBox "Exported to: {path}"
        }
        catch (Exception)
        {
            ExportBtn.Content = "EXPORT";
            // TODO dialog: was MessageBox "Export failed: {ex.Message}"
        }
        finally
        {
            ExportBtn.IsEnabled = true;
        }
    }
}
