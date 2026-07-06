using System;
using Avalonia;

namespace KlilaxPlayer;

internal static class Program
{
    // Avalonia entry point. Keep this minimal, most setup is in App.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
