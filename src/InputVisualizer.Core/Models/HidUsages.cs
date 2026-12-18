namespace InputVisualizer.Core.Models;

/// <summary>HID usage constants this app relies on.</summary>
public static class HidUsages
{
    public const ushort GenericDesktopPage = 0x01;
    public const ushort SimulationPage = 0x02;
    public const ushort ButtonPage = 0x09;

    public const ushort Joystick = 0x04;
    public const ushort GamePad = 0x05;
    public const ushort MultiAxis = 0x08;

    public const ushort HatSwitch = 0x39;

    /// <summary>The top-level collections listed as game controllers. Mouse, keyboard and keypad are never listed.</summary>
    public static bool IsGameController(ushort usagePage, ushort usage) =>
        usagePage == GenericDesktopPage && usage is Joystick or GamePad or MultiAxis;
}
