using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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

    private ImageSource? _artCache;
    public ImageSource? Art
    {
        get
        {
            if (_artCache != null) return _artCache;
            if (ArtBytes == null || ArtBytes.Length == 0) return null;
            try
            {
                var img = new BitmapImage();
                using var ms = new MemoryStream(ArtBytes);
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = ms;
                img.EndInit();
                img.Freeze();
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
