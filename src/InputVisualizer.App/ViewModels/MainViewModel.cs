using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InputVisualizer.App.Services;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.Settings;
using InputVisualizer.Core.State;
using Serilog;

namespace InputVisualizer.App.ViewModels;

/// <summary>Controller picker plus the live view of the selected controller.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IInputService _input;
    private readonly IThemeService _theme;
    private readonly SettingsStore _settings;
    private readonly DispatcherTimer _refreshDebounce;

    private IControllerSession? _session;
    // Reused every frame: the latest values are copied in under the state's lock, then read without it.
    private ControllerSnapshot? _snapshot;
    private bool _suppressOpen;
    // The controller the user chose; kept while it is unplugged so it is picked again when it comes back.
    private string? _wantedId;

    private long _rateWindowStartMs;
    private long _rateWindowStartCount;

    public MainViewModel(IInputService input, IThemeService theme, SettingsStore settings)
    {
        _input = input;
        _theme = theme;
        _settings = settings;

        // Until the user picks a theme with the toolbar button, follow the Windows app mode.
        var saved = settings.Load();
        _isDarkMode = saved.Theme switch
        {
            ThemeChoice.Dark => true,
            ThemeChoice.Light => false,
            _ => theme.SystemPrefersDark,
        };
        _theme.Apply(_isDarkMode);

        _input.DevicesChanged += (_, _) =>
        {
            // Plugging a device in produces a burst of notifications (one per collection); refresh once.
            _refreshDebounce!.Stop();
            _refreshDebounce.Start();
        };
        _refreshDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _refreshDebounce.Tick += (_, _) =>
        {
            _refreshDebounce.Stop();
            Refresh();
        };
    }

    public ObservableCollection<ControllerInfo> Controllers { get; } = [];
    public ObservableCollection<AxisViewModel> Axes { get; } = [];
    public ObservableCollection<ButtonViewModel> Buttons { get; } = [];
    public ObservableCollection<HatViewModel> Hats { get; } = [];

    public IReadOnlyList<double> WindowOptions { get; } = [5, 10, 30, 60];

    [ObservableProperty]
    private ControllerInfo? _selectedController;

    /// <summary>Seconds of history the graphs show.</summary>
    [ObservableProperty]
    private double _windowSeconds = 10;

    [ObservableProperty]
    private bool _isPaused;

    /// <summary>Right edge of every graph. Frozen while paused.</summary>
    [ObservableProperty]
    private long _nowMs;

    [ObservableProperty]
    private bool _isDisconnected;

    [ObservableProperty]
    private string _statusMessage = "";

    [ObservableProperty]
    private string _reportRateText = "";

    [ObservableProperty]
    private string _summaryText = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThemeGlyph), nameof(ThemeToolTip))]
    private bool _isDarkMode;

    /// <summary>Segoe MDL2 Assets glyph for the theme button: a sun in dark mode, a moon in light mode.</summary>
    public string ThemeGlyph => IsDarkMode ? "" : "";
    public string ThemeToolTip => IsDarkMode ? "Switch to light mode" : "Switch to dark mode";

    public bool HasControllers => Controllers.Count > 0;
    public bool HasSession => _session is not null;
    public bool HasHats => Hats.Count > 0;
    public bool ShowNoAxesNote => _session is not null && Axes.Count == 0;
    public bool ShowNoButtonsNote => _session is not null && Buttons.Count == 0;

    public void Start()
    {
        try
        {
            _input.Start();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Starting input failed");
            StatusMessage = ex.Message;
            return;
        }
        Refresh();
    }

    [RelayCommand]
    public void Refresh()
    {
        IReadOnlyList<ControllerInfo> found;
        try
        {
            found = _input.GetControllers();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Listing controllers failed");
            StatusMessage = $"Could not list controllers: {ex.Message}";
            return;
        }

        // Clearing the list pushes a null selection back through the binding; ignore it.
        _suppressOpen = true;
        Controllers.Clear();
        foreach (var c in found)
            Controllers.Add(c);
        var wanted = found.FirstOrDefault(c => string.Equals(c.Id, _wantedId, StringComparison.OrdinalIgnoreCase))
                     ?? (_wantedId is null ? found.FirstOrDefault() : null);
        SelectedController = wanted;
        _suppressOpen = false;
        OnPropertyChanged(nameof(HasControllers));

        if (wanted is null)
        {
            if (_session is not null)
            {
                // Keep the last values on screen, marked as disconnected.
                IsDisconnected = true;
                StatusMessage = $"{_session.Controller.Name} was unplugged. Plug it back in to continue.";
            }
            else
            {
                StatusMessage = found.Count == 0 ? "No game controllers found. Plug one in." : "Choose a controller.";
            }
            return;
        }

        // Still the same live device: keep its session (and history) instead of starting over.
        if (_session is { IsConnected: true } && string.Equals(_session.Controller.Id, wanted.Id, StringComparison.OrdinalIgnoreCase))
            return;

        OpenSession(wanted);
    }

    partial void OnSelectedControllerChanged(ControllerInfo? value)
    {
        if (_suppressOpen || value is null)
            return;
        _wantedId = value.Id;
        if (_session is not null && _session.IsConnected && string.Equals(_session.Controller.Id, value.Id, StringComparison.OrdinalIgnoreCase))
            return;
        OpenSession(value);
    }

    private void OpenSession(ControllerInfo controller)
    {
        CloseSession();
        try
        {
            _session = _input.Open(controller);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Opening {Name} ({VidPid}) failed", controller.Name, controller.VidPid);
            StatusMessage = $"Could not read {controller.Name}: {ex.Message}";
            return;
        }

        _wantedId = controller.Id;
        var state = _session.State;
        _snapshot = state.CreateSnapshot();
        var layout = state.Layout;
        for (int i = 0; i < layout.Axes.Count; i++)
            Axes.Add(new AxisViewModel(layout.Axes[i], state.AxisHistories[i]));
        foreach (var b in layout.Buttons)
            Buttons.Add(new ButtonViewModel(b));
        foreach (var h in layout.Hats)
            Hats.Add(new HatViewModel(h));
        RaiseLayoutChanged();

        IsDisconnected = false;
        SummaryText = $"{controller.KindText} · {controller.VidPid} · {Count(layout.Axes.Count, "axis", "axes")} · " +
                      $"{Count(layout.Buttons.Count, "button", "buttons")} · {Count(layout.Hats.Count, "hat", "hats")}";
        StatusMessage = $"Watching {controller.Name}. Input is read even while another window has the focus.";
        _rateWindowStartMs = MonotonicClock.NowMs;
        _rateWindowStartCount = 0;
        ReportRateText = "";
        // The full layout, so a log is enough to see how a device's descriptor was understood.
        Log.Information("Watching {Name} ({VidPid}). Axes: {Axes}. Hats: {Hats}. Buttons: {Buttons}",
            controller.Name, controller.VidPid,
            string.Join(", ", layout.Axes.Select(a => $"{a.Name} [{a.UsagePage:X2}:{a.Usage:X2} {a.Min}..{a.Max} {a.BitSize}b id{a.ReportId}]")),
            string.Join(", ", layout.Hats.Select(h => $"{h.Name} [{h.Min}..{h.Max} {h.BitSize}b id{h.ReportId}]")),
            string.Join(", ", layout.Buttons.Select(b => $"{b.UsagePage:X2}:{b.Usage:X2}")));
    }

    private void CloseSession()
    {
        _session?.Dispose();
        _session = null;
        _snapshot = null;
        Axes.Clear();
        Buttons.Clear();
        Hats.Clear();
        SummaryText = "";
        ReportRateText = "";
        RaiseLayoutChanged();
    }

    /// <summary>Called once per rendered frame: copies the latest state into the view.</summary>
    public void Tick()
    {
        long now = MonotonicClock.NowMs;
        if (!IsPaused)
            NowMs = now;

        var session = _session;
        if (session is null)
            return;
        if (!session.IsConnected && !IsDisconnected)
        {
            IsDisconnected = true;
            StatusMessage = $"{session.Controller.Name} was unplugged. Plug it back in to continue.";
        }
        if (IsPaused)
            return;

        var snapshot = _snapshot!;
        session.State.CopyTo(snapshot);
        for (int i = 0; i < Axes.Count; i++)
            Axes[i].Update(snapshot, i);
        for (int i = 0; i < Buttons.Count; i++)
            Buttons[i].IsPressed = snapshot.Buttons[i];
        for (int i = 0; i < Hats.Count; i++)
            Hats[i].Update(snapshot.HatAngles[i]);

        if (now - _rateWindowStartMs >= 1000)
        {
            long reports = snapshot.ReportCount - _rateWindowStartCount;
            ReportRateText = $"{reports * 1000.0 / (now - _rateWindowStartMs):0} reports/s";
            _rateWindowStartMs = now;
            _rateWindowStartCount = snapshot.ReportCount;
        }
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDarkMode = !IsDarkMode;
        _theme.Apply(IsDarkMode);
        // Once chosen here, the choice sticks instead of following Windows.
        if (_settings.Save(new AppSettings(IsDarkMode ? ThemeChoice.Dark : ThemeChoice.Light)) is { } error)
            Log.Warning(error, "Saving settings to {Path} failed", _settings.Path);
    }

    [RelayCommand]
    private void ClearHistory() => _session?.State.ClearHistory();

    private void RaiseLayoutChanged()
    {
        OnPropertyChanged(nameof(HasSession));
        OnPropertyChanged(nameof(HasHats));
        OnPropertyChanged(nameof(ShowNoAxesNote));
        OnPropertyChanged(nameof(ShowNoButtonsNote));
    }

    private static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";

    public void Dispose()
    {
        _refreshDebounce.Stop();
        CloseSession();
        _input.Dispose();
    }
}
