using System.Windows;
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
        // Input arrives on the service's own thread; this window only draws, once per frame.
        _viewModel.Start();
        CompositionTarget.Rendering += OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e) => _viewModel.Tick();

    protected override void OnClosed(EventArgs e)
    {
        CompositionTarget.Rendering -= OnRendering;
        _viewModel.Dispose();
        base.OnClosed(e);
    }
}
