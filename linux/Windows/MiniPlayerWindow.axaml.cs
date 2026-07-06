using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Windows;

public partial class MiniPlayerWindow : Window
{
    private static readonly Bitmap DefaultArt =
        new Bitmap(AssetLoader.Open(new Uri("avares://KLILAX/Assets/logo.png")));

    public MiniPlayerWindow()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            ServiceHost.Player.TrackChanged += Refresh;
            ServiceHost.Player.PlaybackStateChanged += Refresh;
            Refresh();
        };
        Closed += (_, _) =>
        {
            ServiceHost.Player.TrackChanged -= Refresh;
            ServiceHost.Player.PlaybackStateChanged -= Refresh;
        };
    }

    private void Refresh() => Dispatcher.UIThread.Post(() =>
    {
        var t = ServiceHost.Player.Current;
        TitleText.Text = t?.Title ?? "Nothing playing";
        ArtistText.Text = t?.Artist ?? "—";
        Art.Source = t?.Art ?? DefaultArt;
        PlayBtn.Content = ServiceHost.Player.IsPlaying ? "⏸" : "▶"; // ⏸ / ▶
    });

    private void Root_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            try { BeginMoveDrag(e); } catch { }
        }
    }
    private void PlayPause_Click(object? sender, RoutedEventArgs e) => ServiceHost.Player.TogglePlayPause();
    private void Prev_Click(object? sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Queue.Previous(); if (t != null) ServiceHost.Player.Play(t);
    }
    private void Next_Click(object? sender, RoutedEventArgs e)
    {
        var t = ServiceHost.Queue.Next(userInitiated: true); if (t != null) ServiceHost.Player.Play(t);
    }
    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
    private void Expand_Click(object? sender, RoutedEventArgs e) => Close(); // owner re-shows the main window on Closed
}
