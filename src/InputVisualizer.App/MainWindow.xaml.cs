using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using InputVisualizer.App.Services;
using InputVisualizer.App.ViewModels;

namespace InputVisualizer.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly ThemeService _theme;

    public MainWindow(MainViewModel viewModel, ThemeService theme)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _theme = theme;
        DataContext = viewModel;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _theme.ApplyTitleBar(this);
        // Raw Input delivers WM_INPUT to a window, so the service needs this window's handle and messages.
        var source = (HwndSource)PresentationSource.FromVisual(this)!;
        source.AddHook(WndProc);
        _viewModel.Start(source.Handle);
        CompositionTarget.Rendering += OnRendering;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // Never mark WM_INPUT handled: DefWindowProc must still see it to free the input buffer.
        _viewModel.OnWindowMessage(msg, wParam, lParam);
        return IntPtr.Zero;
    }

    private void OnRendering(object? sender, EventArgs e) => _viewModel.Tick();

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnRendering;
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
