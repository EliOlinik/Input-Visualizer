namespace InputVisualizer.Core.Models;

/// <summary>
/// One input value as the HID descriptor declares it, before it is classified. Win32 fills these from the
/// value and button capabilities; <see cref="Hid.LayoutBuilder"/> turns them into a <see cref="ControllerLayout"/>.
/// </summary>
public sealed record RawValueUsage(
    ushort UsagePage, ushort Usage, int LogicalMin, int LogicalMax, int BitSize, byte ReportId, ushort LinkCollection);

/// <summary>One button usage as the HID descriptor declares it.</summary>
public sealed record RawButtonUsage(ushort UsagePage, ushort Usage, byte ReportId, ushort LinkCollection);

/// <summary>A continuous control (stick axis, throttle, slider, trigger...).</summary>
/// <param name="Min">Logical minimum after <see cref="Hid.HidValue.FixRange"/>.</param>
/// <param name="Max">Logical maximum after <see cref="Hid.HidValue.FixRange"/>.</param>
/// <param name="IsSigned">Whether the raw bits are two's complement and must be sign-extended.</param>
public sealed record AxisDescriptor(
    ushort UsagePage, ushort Usage, string Name, long Min, long Max, bool IsSigned, int BitSize,
    byte ReportId, ushort LinkCollection);

/// <summary>A point-of-view hat. Values outside Min..Max mean "centred".</summary>
public sealed record HatDescriptor(
    ushort UsagePage, ushort Usage, string Name, long Min, long Max, bool IsSigned, int BitSize,
    byte ReportId, ushort LinkCollection);

/// <summary>An on/off control.</summary>
/// <param name="Label">Short text for the button face (the number for numbered buttons).</param>
public sealed record ButtonDescriptor(
    ushort UsagePage, ushort Usage, string Name, string Label, byte ReportId, ushort LinkCollection);

/// <summary>Every input a controller reports, in display order.</summary>
public sealed record ControllerLayout(
    IReadOnlyList<AxisDescriptor> Axes,
    IReadOnlyList<ButtonDescriptor> Buttons,
    IReadOnlyList<HatDescriptor> Hats)
{
    public static ControllerLayout Empty { get; } = new([], [], []);
}
