using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using KlilaxPlayer.Models;

namespace KlilaxPlayer.Services;

public sealed class LibraryScanProgress
{
    public int Scanned { get; init; }
    public int Total { get; init; }
    public string? CurrentFile { get; init; }
}

public sealed class LibraryService
{
    private static readonly string[] Extensions =
    {
        ".mp3", ".flac", ".wav", ".ogg", ".m4a", ".aac", ".wma"
    };

    private static readonly Regex BpmRegex = new(@"(\d{2,3})\s*bpm",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly ConcurrentDictionary<string, Track> _byId = new();
    private readonly List<FileSystemWatcher> _watchers = new();
    private readonly ConcurrentDictionary<string, DateTime> _pendingWatch = new();

    public event Action? Changed;
    public event Action<LibraryScanProgress>? Progress;

    public LibraryService() { LoadCache(); }

    public IReadOnlyList<Track> All => _byId.Values.OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase).ToArray();

    public Track? Find(string id) => _byId.TryGetValue(id, out var t) ? t : null;

    public async Task ScanFoldersAsync(IEnumerable<string> folders)
    {
        var files = new List<string>();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                var found = Directory.EnumerateFiles(folder, "*.*", SearchOption.AllDirectories)
                    .Where(p => Extensions.Contains(Path.GetExtension(p).ToLowerInvariant()));
                files.AddRange(found);
            }
            catch { /* skip unreachable subdirs */ }
        }

        int total = files.Count;
        int scanned = 0;
        // ConcurrentDictionary: plain HashSet.Remove from Parallel.ForEach workers corrupts state
        var toRemove = new ConcurrentDictionary<string, byte>(_byId.Keys.Select(k => new KeyValuePair<string, byte>(k, 0)));

        await Task.Run(() =>
        {
            Parallel.ForEach(files, path =>
            {
                var t = ReadTags(path);
                if (t != null)
                {
                    _byId[t.Id] = t;
                    toRemove.TryRemove(t.Id, out _);
                }
                int done = System.Threading.Interlocked.Increment(ref scanned);
                if (done % 25 == 0 || done == total)
                    Progress?.Invoke(new LibraryScanProgress { Scanned = done, Total = total, CurrentFile = path });
            });
        });

        // Remove tracks whose files no longer exist
        foreach (var id in toRemove.Keys) _byId.TryRemove(id, out _);

        Changed?.Invoke();
        SaveCache();
    }

    public void Watch(IEnumerable<string> folders)
    {
        StopWatching();
        foreach (var folder in folders)
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                var w = new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                    EnableRaisingEvents = true
                };
                w.Created += (_, e) => DebouncedAdd(e.FullPath);
                w.Changed += (_, e) => DebouncedAdd(e.FullPath);
                w.Renamed += (_, e) => { Remove(e.OldFullPath); DebouncedAdd(e.FullPath); };
                w.Deleted += (_, e) => Remove(e.FullPath);
                _watchers.Add(w);
            }
            catch { }
        }
    }

    public void StopWatching()
    {
        foreach (var w in _watchers)
        {
            try { w.EnableRaisingEvents = false; w.Dispose(); } catch { }
        }
        _watchers.Clear();
    }

    /// <summary>FileSystemWatcher fires repeatedly during a copy; wait for the
    /// events to settle before reading tags so we don't index half-copied files.</summary>
    private void DebouncedAdd(string path)
    {
        var stamp = DateTime.UtcNow;
        _pendingWatch[path] = stamp;
        _ = Task.Run(async () =>
        {
            await Task.Delay(750);
            // Only the latest event for this path proceeds
            if (_pendingWatch.TryGetValue(path, out var latest) && latest == stamp)
            {
                _pendingWatch.TryRemove(path, out _);
                TryAdd(path);
            }
        });
    }

    private void TryAdd(string path)
    {
        if (!Extensions.Contains(Path.GetExtension(path).ToLowerInvariant())) return;
        try
        {
            var t = ReadTags(path);
            if (t != null)
            {
                _byId[t.Id] = t;
                Changed?.Invoke();
            }
        }
        catch { }
    }

    private void Remove(string path)
    {
        var id = Track.BuildId(path);
        if (_byId.TryRemove(id, out _)) Changed?.Invoke();
    }

    // ----- library cache: instant startup library (no art) refreshed by the next scan -----
    private sealed record CachedTrack(string Id, string Path, string Title, string Artist, string Album, long DurationTicks, int? Bpm);

    private void LoadCache()
    {
        try
        {
            if (!File.Exists(AppSettings.LibraryCachePath)) return;
            var arr = System.Text.Json.JsonSerializer.Deserialize<CachedTrack[]>(File.ReadAllText(AppSettings.LibraryCachePath));
            if (arr == null) return;
            foreach (var c in arr)
            {
                if (!File.Exists(c.Path)) continue;
                _byId[c.Id] = new Track
                {
                    Id = c.Id, Path = c.Path, Title = c.Title, Artist = c.Artist,
                    Album = c.Album, Duration = TimeSpan.FromTicks(c.DurationTicks), Bpm = c.Bpm
                };
            }
        }
        catch { }
    }

    private void SaveCache()
    {
        try
        {
            var arr = _byId.Values
                .Select(t => new CachedTrack(t.Id, t.Path, t.Title, t.Artist, t.Album, t.Duration.Ticks, t.Bpm))
                .ToArray();
            Directory.CreateDirectory(AppSettings.StorageDir);
            File.WriteAllText(AppSettings.LibraryCachePath, System.Text.Json.JsonSerializer.Serialize(arr));
        }
        catch { }
    }

    private static Track? ReadTags(string path)
    {
        try
        {
            using var f = TagLib.File.Create(path);
            var tag = f.Tag;
            var name = Path.GetFileNameWithoutExtension(path);
            var title = string.IsNullOrWhiteSpace(tag.Title) ? name : tag.Title;
            var artist = string.IsNullOrWhiteSpace(tag.FirstPerformer) ? "unknown" : tag.FirstPerformer;
            var album = tag.Album ?? "";
            var duration = f.Properties?.Duration ?? TimeSpan.Zero;
            byte[]? art = tag.Pictures?.FirstOrDefault()?.Data?.Data;

            int? bpm = null;
            var m = BpmRegex.Match(name);
            if (m.Success && int.TryParse(m.Groups[1].Value, out var v)) bpm = v;
            else if (tag.BeatsPerMinute > 0) bpm = (int)tag.BeatsPerMinute;

            return new Track
            {
                Id = Track.BuildId(path),
                Path = path,
                Title = title,
                Artist = artist,
                Album = album,
                Duration = duration,
                ArtBytes = art,
                Bpm = bpm
            };
        }
        catch
        {
            // Some files with bad tags: fall back to filename
            try
            {
                return new Track
                {
                    Id = Track.BuildId(path),
                    Path = path,
                    Title = Path.GetFileNameWithoutExtension(path),
                    Artist = "unknown",
                    Album = "",
                    Duration = TimeSpan.Zero
                };
            }
            catch { return null; }
        }
    }
}
