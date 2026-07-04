using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using KlilaxPlayer.Audio;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Views;

public partial class NowPlayingView : UserControl
{
    private static readonly ImageSource DefaultArt =
        new BitmapImage(new Uri("pack://application:,,,/Assets/logo.png"));

    private bool _dragging;
    private bool _wiringChips;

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

    private void OnSleepChanged() => Dispatcher.Invoke(RefreshSleepButton);

    private void OnAny() => Dispatcher.Invoke(Refresh);
    private void OnPos() => Dispatcher.Invoke(RefreshSeek);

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
        PlayBtn.Content = ServiceHost.Player.IsPlaying ? "" : "";
        FavBtn.Foreground = (t != null && ServiceHost.Favorites.IsFavorite(t.Id))
            ? (Brush)Application.Current.Resources["Neon"]
            : (Brush)Application.Current.Resources["Muted"];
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

    private void PanSpeed_Click(object sender, RoutedEventArgs e)
    {
        if (_wiringChips || sender is not System.Windows.Controls.Primitives.ToggleButton tb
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
        EffectHint.Text = msg;
        EffectHint.Visibility = Visibility.Visible;
        EffectHint.BeginAnimation(OpacityProperty, null);
        EffectHint.Opacity = 1;
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(700)) { BeginTime = TimeSpan.FromSeconds(6) };
        fade.Completed += (_, _) => EffectHint.Visibility = Visibility.Collapsed;
        EffectHint.BeginAnimation(OpacityProperty, fade);
    }

    private void Room_Click(object sender, RoutedEventArgs e)
    {
        if (_wiringChips || sender is not System.Windows.Controls.Primitives.ToggleButton tb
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

    private void Bass_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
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

    private void SeekBar_DragStarted(object sender, DragStartedEventArgs e) => _dragging = true;
    private void SeekBar_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _dragging = false;
        ServiceHost.Player.Seek(TimeSpan.FromSeconds(SeekBar.Value));
    }
    private void SeekBar_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        // Thumb drags are handled by DragCompleted (which fires after this);
        // this path only covers plain clicks on the track.
        if (_dragging) return;
        ServiceHost.Player.Seek(TimeSpan.FromSeconds(SeekBar.Value));
    }

    private void Collapse_Click(object sender, RoutedEventArgs e) => Collapsed?.Invoke();
    private void PlayPause_Click(object sender, RoutedEventArgs e) => ServiceHost.Player.TogglePlayPause();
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
    private void Shuffle_Click(object sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.ToggleShuffle();
        RefreshTransportState();
    }
    private void Repeat_Click(object sender, RoutedEventArgs e)
    {
        ServiceHost.Queue.CycleRepeat();
        RefreshTransportState();
    }

    private void RefreshTransportState()
    {
        var neon = (Brush)Application.Current.Resources["Neon"];
        var white = (Brush)Application.Current.Resources["White"];
        ShuffleBtn.Foreground = ServiceHost.Queue.Shuffle ? neon : white;
        RepeatBtn.Foreground = ServiceHost.Queue.Repeat == RepeatMode.Off ? white : neon;
        RepeatBtn.Content = ServiceHost.Queue.Repeat == RepeatMode.One ? "" : "";
    }

    private void Fav_Click(object sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Player.Current;
        if (t != null) ServiceHost.Favorites.Toggle(t.Id);
    }

    // ============ Sleep timer ============
    private void Sleep_Click(object sender, RoutedEventArgs e)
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
        menu.IsOpen = true;
    }

    private void RefreshSleepButton()
    {
        SleepBtn.Content = ServiceHost.SleepTimer.IsActive
            ? $"TIMER {Math.Ceiling(ServiceHost.SleepTimer.Remaining.TotalMinutes)}m"
            : "TIMER";
    }

    // ============ Save Vibe recipe ============
    private void SaveVibe_Click(object sender, RoutedEventArgs e)
    {
        var chain = ServiceHost.Player.Chain;
        if (chain == null)
        {
            MessageBox.Show(Window.GetWindow(this), "Play a track first, then save its effect combo.",
                "KLILAX", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var name = PromptText("Save Vibe Recipe", "Name this vibe:");
        if (string.IsNullOrWhiteSpace(name)) return;
        ServiceHost.Recipes.Save(RecipesService.Capture(name.Trim(), chain));
    }

    /// <summary>Minimal dark modal text prompt (WPF has no built-in input box).</summary>
    private string? PromptText(string title, string label)
    {
        var owner = Window.GetWindow(this);
        var box = new TextBox { MinWidth = 260, Padding = new Thickness(8, 6, 8, 6) };
        var ok = new Button { Content = "Save", IsDefault = true, Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(18, 6, 18, 6) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8) });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var dlg = new Window
        {
            Title = title,
            Content = panel,
            Owner = owner,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStyle = WindowStyle.ToolWindow,
            ShowInTaskbar = false
        };
        ok.Click += (_, _) => dlg.DialogResult = true;
        box.Focus();
        return dlg.ShowDialog() == true ? box.Text : null;
    }

    // ============ Export ============
    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var track = ServiceHost.Player.Current;
        var chain = ServiceHost.Player.Chain;
        if (track == null || chain == null)
        {
            MessageBox.Show(Window.GetWindow(this), "Play a track first, then export it with the current effects.",
                "KLILAX", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Export with effects",
            FileName = $"{track.Title} (KLILAX)",
            Filter = "MP3 audio|*.mp3|WAV audio|*.wav",
            DefaultExt = ".mp3"
        };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;

        ExportBtn.IsEnabled = false;
        try
        {
            var progress = new Progress<ExportProgress>(p =>
                ExportBtn.Content = p.Percent >= 1 ? "EXPORT" : $"{(int)(p.Percent * 100)}%");
            await ExportService.ExportAsync(track, dlg.FileName, chain, progress);
            ExportBtn.Content = "EXPORT";
            MessageBox.Show(Window.GetWindow(this), $"Exported to:\n{dlg.FileName}",
                "KLILAX", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            ExportBtn.Content = "EXPORT";
            MessageBox.Show(Window.GetWindow(this), $"Export failed: {ex.Message}",
                "KLILAX", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            ExportBtn.IsEnabled = true;
        }
    }
}
