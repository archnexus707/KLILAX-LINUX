using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace KlilaxPlayer.Services;

public sealed class RecentService
{
    private const int Cap = 100;
    private readonly List<string> _ids = new();
    private readonly object _lock = new();

    public event Action? Changed;

    public RecentService() { Load(); }

    public IReadOnlyList<string> All()
    {
        lock (_lock) return _ids.ToArray();
    }

    public void Push(string id)
    {
        lock (_lock)
        {
            _ids.Remove(id);
            _ids.Insert(0, id);
            if (_ids.Count > Cap) _ids.RemoveRange(Cap, _ids.Count - Cap);
        }
        Save();
        Changed?.Invoke();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(AppSettings.RecentPath)) return;
            var arr = JsonSerializer.Deserialize<string[]>(File.ReadAllText(AppSettings.RecentPath));
            if (arr == null) return;
            lock (_lock) { _ids.Clear(); _ids.AddRange(arr); }
        }
        catch
        {
            // Corrupt file: set it aside instead of letting the next Save() overwrite it with nothing.
            try { File.Move(AppSettings.RecentPath, AppSettings.RecentPath + ".corrupt", true); } catch { }
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(AppSettings.StorageDir);
            string[] arr;
            lock (_lock) arr = _ids.ToArray();
            File.WriteAllText(AppSettings.RecentPath,
                JsonSerializer.Serialize(arr, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
