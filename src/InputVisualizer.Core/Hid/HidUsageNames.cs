using InputVisualizer.Core.Models;

namespace InputVisualizer.Core.Hid;

/// <summary>Readable names for the HID usages game controllers use.</summary>
public static class HidUsageNames
{
    private static readonly Dictionary<ushort, string> GenericDesktop = new()
    {
        [0x30] = "X", [0x31] = "Y", [0x32] = "Z",
        [0x33] = "Rx", [0x34] = "Ry", [0x35] = "Rz",
        [0x36] = "Slider", [0x37] = "Dial", [0x38] = "Wheel", [0x39] = "Hat",
        [0x3D] = "Start", [0x3E] = "Select",
        [0x40] = "Vx", [0x41] = "Vy", [0x42] = "Vz",
        [0x43] = "Vbrx", [0x44] = "Vbry", [0x45] = "Vbrz",
        [0x90] = "D-pad up", [0x91] = "D-pad down", [0x92] = "D-pad right", [0x93] = "D-pad left",
    };

    private static readonly Dictionary<ushort, string> Simulation = new()
    {
        [0xB0] = "Aileron", [0xB1] = "Aileron trim", [0xB2] = "Anti-torque", [0xB3] = "Autopilot",
        [0xB4] = "Chaff", [0xB5] = "Collective", [0xB6] = "Dive brake", [0xB7] = "Countermeasures",
        [0xB8] = "Elevator", [0xB9] = "Elevator trim", [0xBA] = "Rudder", [0xBB] = "Throttle",
        [0xBC] = "Comms", [0xBD] = "Flare", [0xBE] = "Landing gear", [0xBF] = "Toe brake",
        [0xC0] = "Trigger", [0xC1] = "Weapons arm", [0xC2] = "Weapons select", [0xC3] = "Wing flaps",
        [0xC4] = "Accelerator", [0xC5] = "Brake", [0xC6] = "Clutch", [0xC7] = "Shifter",
        [0xC8] = "Steering", [0xC9] = "Turret", [0xCA] = "Barrel elevation",
    };

    public static string Get(ushort usagePage, ushort usage)
    {
        switch (usagePage)
        {
            case HidUsages.GenericDesktopPage when GenericDesktop.TryGetValue(usage, out var desktop):
                return desktop;
            case HidUsages.SimulationPage when Simulation.TryGetValue(usage, out var simulation):
                return simulation;
            case HidUsages.ButtonPage:
                return $"Button {usage}";
            default:
                return $"Usage {usagePage:X2}:{usage:X2}";
        }
    }
}
