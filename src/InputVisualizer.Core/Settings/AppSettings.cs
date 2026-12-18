namespace InputVisualizer.Core.Settings;

/// <summary>The app's colour theme.</summary>
public enum ThemeChoice
{
    /// <summary>Follow the Windows "app mode" setting.</summary>
    System,
    Light,
    Dark,
}

/// <summary>User preferences kept between runs.</summary>
public sealed record AppSettings(ThemeChoice Theme = ThemeChoice.System)
{
    public static AppSettings Default { get; } = new();
}
