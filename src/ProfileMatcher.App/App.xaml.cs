using System.IO;
using System.Windows;
using System.Windows.Threading;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Ocr;
using ProfileMatcher.Core.Services;
using ProfileMatcher.Core.Storage;
using Serilog;

namespace ProfileMatcher.App;

/// <summary>Wires the Core services together once at start-up.</summary>
public sealed class AppServices
{
    public required AppSettings Settings { get; init; }
    public required ILogger Log { get; init; }
    public required string LogFolder { get; init; }
    public required DocumentTextExtractor Extractor { get; init; }
    public required BrideService Bride { get; init; }
    public required FollowUpStore FollowUps { get; init; }
    public required ProfileStore Store { get; init; }
    public required ProcessingService Processing { get; init; }

    public static AppServices Create()
    {
        var settingsFile = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var settings = AppSettings.Load(settingsFile);

        var logFolder = Path.IsPathRooted(settings.Paths.LogFolder)
            ? settings.Paths.LogFolder
            : Path.Combine(AppContext.BaseDirectory, settings.Paths.LogFolder);
        Directory.CreateDirectory(logFolder);

        var log = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .WriteTo.File(Path.Combine(logFolder, "profilematcher-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 60,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        log.Information("Profile Matcher starting. Settings: {Settings}", settingsFile);

        var ocr = new OcrPipeline(settings.Ocr, log);
        var extractor = new DocumentTextExtractor(settings.Ocr, ocr, log);
        var followUps = new FollowUpStore(settings.Paths.FollowUpFile);
        var store = new ProfileStore(settings.Paths, followUps, log);

        return new AppServices
        {
            Settings = settings,
            Log = log,
            LogFolder = logFolder,
            Extractor = extractor,
            Bride = new BrideService(settings.Paths, extractor, log),
            FollowUps = followUps,
            Store = store,
            Processing = new ProcessingService(settings.Paths, extractor, store, log),
        };
    }
}

public partial class App : Application
{
    public static AppServices Services { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            Services = AppServices.Create();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"The application could not start.\n\n{ex.Message}", "Profile Matcher", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        DispatcherUnhandledException += OnUnhandled;
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Services.Log.Error(e.Exception, "Unhandled error in the user interface");
        MessageBox.Show($"Something went wrong:\n\n{e.Exception.Message}\n\nDetails are in the log file.", "Profile Matcher",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
