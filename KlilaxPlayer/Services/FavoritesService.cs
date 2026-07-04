using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace KlilaxPlayer.Services;

public sealed class FavoritesService
{
    private readonly HashSet<string> _ids = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public event Action? Changed;

    public FavoritesService() { Load(); }

    public bool IsFavorite(string id)
    {
        lock (_lock) return _ids.Contains(id);
    }

    public void Toggle(string id)
    {
        lock (_lock)
        {
            if (!_ids.Add(id)) _ids.Remove(id);
        }
        Save();
        Changed?.Invoke();
    }

    public IReadOnlyList<string> All()
    {
        lock (_lock) return _ids.ToArray();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(AppSettings.FavoritesPath)) return;
            var arr = JsonSerializer.Deserialize<string[]>(File.ReadAllText(AppSettings.FavoritesPath));
            if (arr == null) return;
            lock (_lock) { _ids.Clear(); foreach (var x in arr) _ids.Add(x); }
        }
        catch
        {
            // Corrupt file: set it aside instead of letting the next Save() overwrite it with nothing.
            try { File.Move(AppSettings.FavoritesPath, AppSettings.FavoritesPath + ".corrupt", true); } catch { }
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(AppSettings.StorageDir);
            string[] arr;
            lock (_lock) arr = _ids.ToArray();
            File.WriteAllText(AppSettings.FavoritesPath,
                JsonSerializer.Serialize(arr, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
