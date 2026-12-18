namespace InputVisualizer.Core.Models;

/// <summary>A game controller that can be watched: one HID top-level collection (joystick, gamepad or multi-axis).</summary>
/// <param name="Id">Stable identity for the session: the HID device interface path.</param>
/// <param name="Name">Product name as the device reports it, or a fallback built from VID:PID.</param>
/// <param name="Usage">HID usage on the Generic Desktop page (0x04 joystick, 0x05 gamepad, 0x08 multi-axis).</param>
public sealed record ControllerInfo(string Id, string Name, ushort VendorId, ushort ProductId, ushort Usage)
{
    public string VidPid => $"{VendorId:X4}:{ProductId:X4}";

    public string KindText => Usage switch
    {
        HidUsages.Joystick => "Joystick",
        HidUsages.GamePad => "Gamepad",
        HidUsages.MultiAxis => "Multi-axis",
        _ => "Controller",
    };

    public override string ToString() => $"{Name}  ({VidPid})";
}
