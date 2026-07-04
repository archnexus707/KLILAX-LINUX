using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace KlilaxPlayer;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private static readonly string CrashLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KLILAX", "crash.log");

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogCrash(args.ExceptionObject as Exception, "AppDomain");

        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception, "Dispatcher");
            // Keep the app alive for non-fatal UI exceptions; startup failures still surface.
            if (MainWindow?.IsLoaded == true)
                args.Handled = true;
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            LogCrash(args.Exception, "Task");
            args.SetObserved();
        };

        base.OnStartup(e);
    }

    private static void LogCrash(Exception? ex, string source)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrashLogPath)!);
            File.AppendAllText(CrashLogPath,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] ({source}) {ex}\n\n");
        }
        catch
        {
            // Never let the crash logger itself crash the app.
        }
    }
}
