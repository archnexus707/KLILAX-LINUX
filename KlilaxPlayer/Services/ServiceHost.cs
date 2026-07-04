namespace KlilaxPlayer.Services;

/// <summary>
/// Very small ambient service locator. Keeps the top-level services alive for
/// windows and views without pulling in a whole DI framework yet.
/// </summary>
public static class ServiceHost
{
    public static AppSettings Settings { get; } = AppSettings.Load();
    public static LibraryService Library { get; } = new LibraryService();
    public static PlayerService Player { get; } = new PlayerService();
    public static QueueService Queue { get; } = new QueueService();
    public static FavoritesService Favorites { get; } = new FavoritesService();
    public static RecentService Recent { get; } = new RecentService();
    public static RecipesService Recipes { get; } = new RecipesService();
    public static SystemMediaService? SystemMedia { get; } = CreateSystemMedia();
    public static SleepTimerService SleepTimer { get; } = new SleepTimerService();

    private static SystemMediaService? CreateSystemMedia()
    {
        // WinRT media activation can fail (Windows N without the Media Feature
        // Pack, broken WinRT registration). An unguarded throw here would poison
        // the whole ServiceHost type and kill the app at startup.
        try { return new SystemMediaService(); }
        catch { return null; }
    }
}
