using System.IO;
using System.Windows;
using System.Windows.Threading;
using InputVisualizer.App.Fakes;
using InputVisualizer.App.Services;
using InputVisualizer.App.ViewModels;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Settings;
using InputVisualizer.Win32;
using Serilog;

namespace InputVisualizer.App;

public partial class App : Application
{
    // Per-user folder: the app does not run elevated, so ProgramData would not be writable.
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InputVisualizer");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ConfigureLogging();

        bool useFakes = e.Args.Contains("--fake", StringComparer.OrdinalIgnoreCase);
        Log.Information("Started (pid {Pid}, fakes={Fakes})", Environment.ProcessId, useFakes);

        IInputService input = useFakes ? new FakeInputService() : new RawInputService();
        var theme = new ThemeService();
        var settings = new SettingsStore(Path.Combine(DataDirectory, "settings.json"));
        new MainWindow(new MainViewModel(input, theme, settings), theme).Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("Exiting");
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    private void ConfigureLogging()
    {
        try
        {
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    Path.Combine(LogDirectory, "input-visualizer-.log"),
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    shared: true,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();
        }
        catch
        {
            // Logging is best effort; the app still works without it.
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            Log.Fatal(args.ExceptionObject as Exception, "Unhandled exception (terminating: {Terminating})", args.IsTerminating);
            Log.CloseAndFlush();
        };
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI exception");
        MessageBox.Show($"Something went wrong. The app is still running.\n\n{e.Exception.Message}\n\nDetails were written to:\n{LogDirectory}",
            "Input Visualizer", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
