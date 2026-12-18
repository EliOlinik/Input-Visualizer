namespace InputVisualizer.Core.Hid;

/// <summary>Converts a hat switch value into a compass angle.</summary>
public static class HatDirection
{
    /// <summary>
    /// Angle in degrees clockwise from up, or null when the hat is centred. Hats report one step per position
    /// (usually 8, sometimes 4) and signal "centred" with a value outside the logical range (the null state).
    /// </summary>
    public static int? ToAngle(long value, long min, long max)
    {
        long steps = max - min + 1;
        if (steps < 2 || value < min || value > max)
            return null;
        return (int)Math.Round((value - min) * 360.0 / steps) % 360;
    }

    /// <summary>Short compass name for an angle from <see cref="ToAngle"/>.</summary>
    public static string ToText(int? angle)
    {
        if (angle is null)
            return "Centre";
        string[] names = ["Up", "Up-right", "Right", "Down-right", "Down", "Down-left", "Left", "Up-left"];
        int sector = (int)Math.Round(((angle.Value % 360) + 360) % 360 / 45.0) % 8;
        return names[sector];
    }
}
