using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace KlilaxPlayer.Services;

public sealed class AppSettings
{
    public List<string> MusicFolders { get; set; } = new();
    public float Volume { get; set; } = 0.75f;
    public string RepeatMode { get; set; } = "Off";
    public bool Shuffle { get; set; } = false;
    public string? OutputDeviceId { get; set; }
    public bool AudioTipShown { get; set; }
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 1360;
    public double WindowHeight { get; set; } = 820;

    public static string StorageDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KLILAX");

    public static string SettingsPath => Path.Combine(StorageDir, "settings.json");
    public static string FavoritesPath => Path.Combine(StorageDir, "favorites.json");
    public static string RecentPath => Path.Combine(StorageDir, "recent.json");
    public static string RecipesPath => Path.Combine(StorageDir, "recipes.json");
    public static string LibraryCachePath => Path.Combine(StorageDir, "library.json");

    private static readonly JsonSerializerOptions Opts = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            Directory.CreateDirectory(StorageDir);
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var s = JsonSerializer.Deserialize<AppSettings>(json);
                if (s != null) return EnsureDefaults(s);
            }
        }
        catch { }
        return EnsureDefaults(new AppSettings());
    }

    private static AppSettings EnsureDefaults(AppSettings s)
    {
        if (s.MusicFolders.Count == 0)
        {
            var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (!string.IsNullOrWhiteSpace(music)) s.MusicFolders.Add(music);
        }
        return s;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(StorageDir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, Opts));
        }
        catch { }
    }
}
