using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KlilaxPlayer.Services;
using NAudio.CoreAudioApi;

namespace KlilaxPlayer.Views;

public partial class SettingsView : UserControl
{
    private sealed record DeviceItem(string? Id, string Name)
    {
        public override string ToString() => Name;
    }

    private bool _loadingDevices;

    public SettingsView()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            RefreshFolders();
            LoadDevices();
            StorageText.Text = $"Settings, favorites, recipes and the library cache live in {AppSettings.StorageDir}";
            ServiceHost.Library.Progress += OnProgress;
            ServiceHost.Library.Changed += OnLibraryChanged;
        };
        Unloaded += (_, _) =>
        {
            ServiceHost.Library.Progress -= OnProgress;
            ServiceHost.Library.Changed -= OnLibraryChanged;
        };
    }

    private void OnProgress(LibraryScanProgress p) => Dispatcher.Invoke(() =>
        ScanStatus.Text = $"Scanning… {p.Scanned}/{p.Total}");

    private void OnLibraryChanged() => Dispatcher.BeginInvoke(() =>
        ScanStatus.Text = $"{ServiceHost.Library.All.Count} tracks in library");

    // ============ Music folders ============
    private void RefreshFolders()
    {
        FoldersList.ItemsSource = null;
        FoldersList.ItemsSource = ServiceHost.Settings.MusicFolders.ToArray();
        ScanStatus.Text = $"{ServiceHost.Library.All.Count} tracks in library";
    }

    private async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Add music folder" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var folder = dlg.FolderName;
        if (!ServiceHost.Settings.MusicFolders.Contains(folder))
        {
            ServiceHost.Settings.MusicFolders.Add(folder);
            ServiceHost.Settings.Save();
        }
        RefreshFolders();
        await ServiceHost.Library.ScanFoldersAsync(ServiceHost.Settings.MusicFolders);
        ServiceHost.Library.Watch(ServiceHost.Settings.MusicFolders);
    }

    private async void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (FoldersList.SelectedItem is not string folder) return;
        ServiceHost.Settings.MusicFolders.Remove(folder);
        ServiceHost.Settings.Save();
        RefreshFolders();
        // Rescan so tracks from the removed folder drop out of the library.
        await ServiceHost.Library.ScanFoldersAsync(ServiceHost.Settings.MusicFolders);
        ServiceHost.Library.Watch(ServiceHost.Settings.MusicFolders);
    }

    private async void Rescan_Click(object sender, RoutedEventArgs e)
    {
        var folders = ServiceHost.Settings.MusicFolders.Where(Directory.Exists).ToArray();
        if (folders.Length == 0) { ScanStatus.Text = "No folders to scan."; return; }
        await ServiceHost.Library.ScanFoldersAsync(folders);
        ServiceHost.Library.Watch(folders);
    }

    // ============ Audio output ============
    private void LoadDevices()
    {
        _loadingDevices = true;
        try
        {
            var items = new System.Collections.Generic.List<DeviceItem> { new(null, "System default") };
            try
            {
                using var enumr = new MMDeviceEnumerator();
                foreach (var dev in enumr.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
                {
                    var kind = PlayerService.FormFactorLabel(dev);
                    var name = string.IsNullOrEmpty(kind) ? dev.FriendlyName : $"{dev.FriendlyName}  ·  {kind}";
                    items.Add(new DeviceItem(dev.ID, name));
                }
            }
            catch { }
            DeviceCombo.ItemsSource = items;
            var savedId = ServiceHost.Settings.OutputDeviceId;
            DeviceCombo.SelectedItem = items.FirstOrDefault(d => d.Id == savedId) ?? items[0];
        }
        finally
        {
            _loadingDevices = false;
        }
    }

    private void Device_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingDevices || DeviceCombo.SelectedItem is not DeviceItem item) return;
        ServiceHost.Player.SetOutputDevice(item.Id);
    }

    // ============ Data ============
    private void OpenData_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(AppSettings.StorageDir);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = AppSettings.StorageDir,
                UseShellExecute = true
            });
        }
        catch { }
    }
}
