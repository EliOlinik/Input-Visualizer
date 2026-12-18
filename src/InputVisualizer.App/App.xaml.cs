using System.IO;
using System.Windows;
using System.Windows.Threading;
using InputVisualizer.App.Fakes;
using InputVisualizer.App.Services;
using InputVisualizer.App.ViewModels;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Diagnostics;
using InputVisualizer.Core.Settings;
using InputVisualizer.Core.State;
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

    private readonly ErrorThrottle _errorThrottle = new();
    private bool _errorDialogOpen;

    /// <summary>
    /// Logs an unexpected UI error and tells the user once. A layout or render error repeats on every pass, and
    /// showing a modal dialog from here used to crash the app: the dialog's nested message loop laid the window
    /// out again, the error was raised again inside this handler, and the nesting overflowed the stack. Now each
    /// distinct error is shown once, never while another error dialog is open, and only after the failing
    /// layout pass has unwound. Repeats are counted and summarised in the log.
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        var ex = e.Exception;
        string key = ErrorThrottle.KeyFor(ex);

        switch (_errorThrottle.Report(key, MonotonicClock.NowMs, out int repeats))
        {
            case ErrorAction.ShowAndLog:
                Log.Error(ex, "Unhandled UI exception");
                // Normal priority: after the failing layout pass unwinds, but ahead of the next one. At Background
                // it would never run while layout fails on every pass (tried: 12,000 errors, no dialog).
                if (!_errorDialogOpen)
                    Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => ShowErrorDialog(ex));
                break;
            case ErrorAction.LogSummary:
                Log.Error("Unhandled UI exception repeated {Repeats} more times ({Total} in all): {Error}",
                    repeats, _errorThrottle.TotalFor(key), key);
                break;
        }
    }

    private void ShowErrorDialog(Exception ex)
    {
        if (_errorDialogOpen)
            return;
        _errorDialogOpen = true;
        try
        {
            // Owned by the main window so it stays in front of the app and belongs to it. (Windows still centres
            // a message box on the screen, not on its owner.)
            var owner = MainWindow is { IsVisible: true } main ? main : null;
            string text =
                $"Something went wrong. The app is still running.\n\n{ex.Message}\n\n" +
                $"If it happens again it is only written to the log, not shown again. Details are in:\n{LogDirectory}";
            if (owner is not null)
                MessageBox.Show(owner, text, "Input Visualizer", MessageBoxButton.OK, MessageBoxImage.Error);
            else
                MessageBox.Show(text, "Input Visualizer", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _errorDialogOpen = false;
        }
    }
}
