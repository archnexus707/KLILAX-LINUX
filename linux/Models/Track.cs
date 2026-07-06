using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Media.Imaging;

namespace KlilaxPlayer.Models;

public sealed class Track
{
    public required string Id { get; init; }
    public required string Path { get; init; }
    public required string Title { get; init; }
    public required string Artist { get; init; }
    public required string Album { get; init; }
    public required TimeSpan Duration { get; init; }
    public byte[]? ArtBytes { get; init; }
    public int? Bpm { get; init; }

    private Avalonia.Media.Imaging.Bitmap? _artCache;
    public Avalonia.Media.Imaging.Bitmap? Art
    {
        get
        {
            if (_artCache != null) return _artCache;
            if (ArtBytes == null || ArtBytes.Length == 0) return null;
            try
            {
                var img = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(ArtBytes));
                _artCache = img;
                return img;
            }
            catch { return null; }
        }
    }

    public string DurationText =>
        Duration.TotalHours >= 1
            ? $"{(int)Duration.TotalHours}:{Duration.Minutes:D2}:{Duration.Seconds:D2}"
            : $"{Duration.Minutes}:{Duration.Seconds:D2}";

    public static string BuildId(string fullPath)
    {
        var bytes = Encoding.UTF8.GetBytes(fullPath.ToLowerInvariant());
        var hash = SHA1.HashData(bytes);
        return Convert.ToHexString(hash);
    }
}
