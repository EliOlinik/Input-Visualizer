using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace InputVisualizer.App.Services;

/// <summary>Switches the app between the light and dark palettes.</summary>
public interface IThemeService
{
    /// <summary>Whether Windows is set to dark mode for apps.</summary>
    bool SystemPrefersDark { get; }

    void Apply(bool dark);
}

/// <summary>
/// Swaps the palette dictionary (the first merged dictionary in App.xaml) and asks Windows to draw the title
/// bars of open windows in the matching colour.
/// </summary>
public sealed class ThemeService : IThemeService
{
    private static readonly Uri LightUri = new("pack://application:,,,/InputVisualizer.App;component/Themes/Light.xaml");
    private static readonly Uri DarkUri = new("pack://application:,,,/InputVisualizer.App;component/Themes/Dark.xaml");

    // DWMWA_USE_IMMERSIVE_DARK_MODE. Supported from Windows 10 20H1; older builds ignore it.
    private const int DwmwaUseImmersiveDarkMode = 20;

    public bool IsDark { get; private set; }

    public bool SystemPrefersDark
    {
        get
        {
            // The Settings app's "Choose your app mode". Missing on old builds, which only had light apps.
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
    }

    public void Apply(bool dark)
    {
        IsDark = dark;
        var dictionaries = Application.Current.Resources.MergedDictionaries;
        dictionaries[0] = new ResourceDictionary { Source = dark ? DarkUri : LightUri };
        foreach (Window window in Application.Current.Windows)
            ApplyTitleBar(window);
    }

    /// <summary>Call once a window has a handle (SourceInitialized); <see cref="Apply"/> covers windows already open.</summary>
    public void ApplyTitleBar(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return;
        int value = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
