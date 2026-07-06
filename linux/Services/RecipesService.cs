using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using KlilaxPlayer.Audio;

namespace KlilaxPlayer.Services;

public sealed class VibeRecipe
{
    public string Name { get; set; } = "";
    public bool EightD { get; set; }
    public string PanSpeed { get; set; } = "Med"; // Slow | Med | Fast | NightDrive
    public string Speed { get; set; } = "Normal"; // Normal | Slowed | Nightcore
    public bool ReverbOn { get; set; }
    public string ReverbRoom { get; set; } = "Plate"; // Plate | Hall | Room | Cave
    public float BassBoostDb { get; set; }
}

public sealed class RecipesService
{
    private readonly List<VibeRecipe> _list = new();
    private readonly object _lock = new();

    public event Action? Changed;

    public RecipesService() { Load(); }

    public IReadOnlyList<VibeRecipe> All() { lock (_lock) return _list.ToArray(); }

    public void Save(VibeRecipe r)
    {
        lock (_lock)
        {
            var existing = _list.FindIndex(x => string.Equals(x.Name, r.Name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) _list[existing] = r;
            else _list.Add(r);
        }
        Persist();
        Changed?.Invoke();
    }

    public void Delete(string name)
    {
        // Same comparison as Save's de-dup, or a case-mismatched delete silently fails
        lock (_lock) { _list.RemoveAll(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)); }
        Persist();
        Changed?.Invoke();
    }

    public void Apply(VibeRecipe r, EffectChain c)
    {
        c.Panner.Enabled = r.EightD;
        c.Panner.Speed = Enum.TryParse<PannerSampleProvider.PanSpeed>(r.PanSpeed, out var ps) ? ps : PannerSampleProvider.PanSpeed.Med;
        c.CurrentSpeed = Enum.TryParse<EffectChain.Speed>(r.Speed, out var sp) ? sp : EffectChain.Speed.Normal;
        c.Reverb.Enabled = r.ReverbOn;
        if (Enum.TryParse<FreeverbSampleProvider.Room>(r.ReverbRoom, out var rm)) c.Reverb.SetRoom(rm);
        c.Eq.SetBassBoost(r.BassBoostDb);
    }

    public static VibeRecipe Capture(string name, EffectChain c) => new()
    {
        Name = name,
        EightD = c.Panner.Enabled,
        PanSpeed = c.Panner.Speed.ToString(),
        Speed = c.CurrentSpeed.ToString(),
        ReverbOn = c.Reverb.Enabled,
        ReverbRoom = c.Reverb.CurrentRoom.ToString(),
        BassBoostDb = c.Eq.BassBoostDb
    };

    private void Load()
    {
        try
        {
            if (!File.Exists(AppSettings.RecipesPath)) return;
            var arr = JsonSerializer.Deserialize<VibeRecipe[]>(File.ReadAllText(AppSettings.RecipesPath));
            if (arr == null) return;
            lock (_lock) { _list.Clear(); _list.AddRange(arr); }
        }
        catch
        {
            // Corrupt file: set it aside instead of letting the next Persist() overwrite it with nothing.
            try { File.Move(AppSettings.RecipesPath, AppSettings.RecipesPath + ".corrupt", true); } catch { }
        }
    }

    private void Persist()
    {
        try
        {
            Directory.CreateDirectory(AppSettings.StorageDir);
            VibeRecipe[] arr;
            lock (_lock) arr = _list.ToArray();
            File.WriteAllText(AppSettings.RecipesPath,
                JsonSerializer.Serialize(arr, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
