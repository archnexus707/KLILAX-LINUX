using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using KlilaxPlayer.Models;
using KlilaxPlayer.Services;

namespace KlilaxPlayer.Views;

public partial class LibraryView : UserControl
{
    private readonly ObservableCollection<Track> _visible = new();
    private IReadOnlyList<Track>? _overrideSource;
    private bool _useLibrary = true;

    public event Action? MoodsClicked;
    public event Action<Track>? PlayRequested;

    public LibraryView()
    {
        InitializeComponent();
        TrackListBox.ItemsSource = _visible;
        Loaded += (_, _) =>
        {
            ServiceHost.Library.Changed += OnLibraryChanged;
            ServiceHost.Library.Progress += OnProgress;
            Refresh();
            _ = ScanIfEmptyAsync();
        };
        Unloaded += (_, _) =>
        {
            ServiceHost.Library.Changed -= OnLibraryChanged;
            ServiceHost.Library.Progress -= OnProgress;
        };
    }

    /// <summary>Show a specific track collection (Favorites, Recent, Mood queue) with a custom header.</summary>
    public void SetOverride(string headerTitle, string headerSub, IReadOnlyList<Track> source)
    {
        _useLibrary = false;
        _overrideSource = source;
        // Change the H1 heading + counts if the view is already loaded
        if (IsLoaded) Refresh();
        else Loaded += (_, _) => Refresh();
    }

    private async System.Threading.Tasks.Task ScanIfEmptyAsync()
    {
        if (!_useLibrary) return;
        if (ServiceHost.Library.All.Count > 0) return;
        var folders = ServiceHost.Settings.MusicFolders.Where(Directory.Exists).ToArray();
        if (folders.Length == 0) return;
        StatusLine.Text = "Scanning...";
        await ServiceHost.Library.ScanFoldersAsync(folders);
        ServiceHost.Library.Watch(folders);
        StatusLine.Text = "";
    }

    private void OnLibraryChanged() => Dispatcher.UIThread.Post(Refresh);
    private void OnProgress(LibraryScanProgress p) => Dispatcher.UIThread.Post(() =>
    {
        StatusLine.Text = $"Scanning… {p.Scanned}/{p.Total}";
    });

    private void Refresh()
    {
        var all = _useLibrary ? ServiceHost.Library.All : (_overrideSource ?? Array.Empty<Track>());
        CountText.Text = $"{all.Count} track{(all.Count == 1 ? "" : "s")}";
        var q = (SearchBox?.Text ?? "").Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? all
            : all.Where(t =>
                t.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                t.Artist.Contains(q, StringComparison.OrdinalIgnoreCase))
              .ToArray();
        _visible.Clear();
        foreach (var t in filtered) _visible.Add(t);
    }

    private void Search_TextChanged(object? sender, TextChangedEventArgs e) => Refresh();

    private void TrackListBox_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (TrackListBox.SelectedItem is Track t) PlayRequested?.Invoke(t);
    }

    private async void Rescan_Click(object? sender, RoutedEventArgs e)
    {
        var folders = ServiceHost.Settings.MusicFolders.Where(Directory.Exists).ToArray();
        if (folders.Length == 0) return;
        StatusLine.Text = "Scanning...";
        await ServiceHost.Library.ScanFoldersAsync(folders);
        ServiceHost.Library.Watch(folders);
        StatusLine.Text = "";
    }

    private async void AddFolder_Click(object? sender, RoutedEventArgs e)
    {
        // WPF Microsoft.Win32.OpenFolderDialog -> Avalonia StorageProvider folder picker.
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Add music folder",
            AllowMultiple = false
        });
        if (picked.Count == 0) return;
        var folder = picked[0].Path.LocalPath;
        if (string.IsNullOrEmpty(folder)) return;

        if (!ServiceHost.Settings.MusicFolders.Contains(folder))
        {
            ServiceHost.Settings.MusicFolders.Add(folder);
            ServiceHost.Settings.Save();
        }
        StatusLine.Text = "Scanning...";
        await ServiceHost.Library.ScanFoldersAsync(ServiceHost.Settings.MusicFolders);
        ServiceHost.Library.Watch(ServiceHost.Settings.MusicFolders);
        StatusLine.Text = "";
    }

    private void OpenMoods_Click(object? sender, RoutedEventArgs e) => MoodsClicked?.Invoke();
}
