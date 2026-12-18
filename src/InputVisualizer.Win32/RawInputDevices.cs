using System.Runtime.InteropServices;
using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using static InputVisualizer.Win32.NativeMethods;

namespace InputVisualizer.Win32;

/// <summary>A game controller Raw Input currently knows, with the handle its input messages carry.</summary>
internal sealed record RawDevice(IntPtr Handle, ControllerInfo Info);

/// <summary>Read-only queries on Raw Input devices and their HID descriptors.</summary>
internal static unsafe class RawInputDevices
{
    // Expanded usage ranges are capped: a few descriptors declare whole pages (thousands of usages) as one range.
    private const int MaxUsagesPerRange = 256;

    public static List<RawDevice> EnumerateGameControllers()
    {
        uint count = 0;
        uint itemSize = (uint)sizeof(RAWINPUTDEVICELIST);
        if (GetRawInputDeviceList(null, ref count, itemSize) == uint.MaxValue)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());

        var list = new RAWINPUTDEVICELIST[count + 8]; // headroom for a device that arrives between the two calls
        count = (uint)list.Length;
        uint got;
        fixed (RAWINPUTDEVICELIST* p = list)
            got = GetRawInputDeviceList(p, ref count, itemSize);
        if (got == uint.MaxValue)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());

        var result = new List<RawDevice>();
        for (int i = 0; i < got; i++)
        {
            if (list[i].dwType != RIM_TYPEHID)
                continue;
            var device = TryDescribe(list[i].hDevice);
            if (device is not null)
                result.Add(device);
        }
        return result;
    }

    private static RawDevice? TryDescribe(IntPtr handle)
    {
        var info = new RID_DEVICE_INFO { cbSize = (uint)sizeof(RID_DEVICE_INFO) };
        uint size = info.cbSize;
        if (GetRawInputDeviceInfo(handle, RIDI_DEVICEINFO, &info, ref size) == uint.MaxValue)
            return null;
        if (info.dwType != RIM_TYPEHID || !HidUsages.IsGameController(info.usUsagePage, info.usUsage))
            return null;

        string? path = GetDevicePath(handle);
        if (path is null)
            return null;

        ushort vid = (ushort)info.dwVendorId;
        ushort pid = (ushort)info.dwProductId;
        string name = GetProductString(path) ?? $"Game controller {vid:X4}:{pid:X4}";
        return new RawDevice(handle, new ControllerInfo(path, name, vid, pid, info.usUsage));
    }

    public static string? GetDevicePath(IntPtr handle)
    {
        uint chars = 0;
        GetRawInputDeviceInfo(handle, RIDI_DEVICENAME, null, ref chars);
        if (chars == 0)
            return null;
        var buffer = new char[chars + 1];
        fixed (char* p = buffer)
        {
            if (GetRawInputDeviceInfo(handle, RIDI_DEVICENAME, p, ref chars) == uint.MaxValue)
                return null;
        }
        string path = new string(buffer).TrimEnd('\0');
        // Older Windows versions return the NT form; CreateFile needs the Win32 form.
        return path.StartsWith(@"\??\", StringComparison.Ordinal) ? @"\\?\" + path[4..] : path;
    }

    private static string? GetProductString(string path)
    {
        // Access 0: enough to query strings, and does not disturb a game that has the device open.
        using var file = CreateFile(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (file.IsInvalid)
            return null;
        // The HID string limit is 126 wide characters plus terminator. One spare (zeroed) char guarantees a
        // terminator even if the device fills the buffer.
        const int MaxBytes = 254;
        char* buffer = stackalloc char[MaxBytes / 2 + 1];
        if (HidD_GetProductString(file, buffer, MaxBytes) == 0)
            return null;
        string name = new string(buffer).Trim();
        return name.Length == 0 ? null : name;
    }

    /// <summary>Copies the device's preparsed HID data into unmanaged memory owned by the caller (free with FreeHGlobal).</summary>
    public static IntPtr GetPreparsedData(IntPtr handle)
    {
        uint size = 0;
        GetRawInputDeviceInfo(handle, RIDI_PREPARSEDDATA, null, ref size);
        if (size == 0)
            throw new InvalidOperationException("The controller did not provide its HID descriptor.");
        IntPtr data = Marshal.AllocHGlobal((int)size);
        if (GetRawInputDeviceInfo(handle, RIDI_PREPARSEDDATA, (void*)data, ref size) == uint.MaxValue)
        {
            Marshal.FreeHGlobal(data);
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        return data;
    }

    /// <summary>Reads the input value and button usages the descriptor declares.</summary>
    public static (List<RawValueUsage> Values, List<RawButtonUsage> Buttons) ReadUsages(IntPtr preparsed)
    {
        if (HidP_GetCaps(preparsed, out var caps) != HIDP_STATUS_SUCCESS)
            throw new InvalidOperationException("The controller's HID descriptor could not be read.");

        var values = new List<RawValueUsage>();
        if (caps.NumberInputValueCaps > 0)
        {
            var valueCaps = new HIDP_VALUE_CAPS[caps.NumberInputValueCaps];
            ushort length = (ushort)valueCaps.Length;
            fixed (HIDP_VALUE_CAPS* p = valueCaps)
                if (HidP_GetValueCaps(HidP_Input, p, ref length, preparsed) != HIDP_STATUS_SUCCESS)
                    length = 0;

            for (int i = 0; i < length; i++)
            {
                var c = valueCaps[i];
                // A single usage with ReportCount > 1 is a value array (vendor blobs, not controls): not an axis.
                if (c.IsRange == 0 && c.ReportCount > 1)
                    continue;
                foreach (ushort usage in Expand(c.IsRange != 0, c.UsageMin, c.UsageMax))
                    values.Add(new RawValueUsage(c.UsagePage, usage, c.LogicalMin, c.LogicalMax, c.BitSize, c.ReportID, c.LinkCollection));
            }
        }

        var buttons = new List<RawButtonUsage>();
        if (caps.NumberInputButtonCaps > 0)
        {
            var buttonCaps = new HIDP_BUTTON_CAPS[caps.NumberInputButtonCaps];
            ushort length = (ushort)buttonCaps.Length;
            fixed (HIDP_BUTTON_CAPS* p = buttonCaps)
                if (HidP_GetButtonCaps(HidP_Input, p, ref length, preparsed) != HIDP_STATUS_SUCCESS)
                    length = 0;

            for (int i = 0; i < length; i++)
            {
                var c = buttonCaps[i];
                foreach (ushort usage in Expand(c.IsRange != 0, c.UsageMin, c.UsageMax))
                    buttons.Add(new RawButtonUsage(c.UsagePage, usage, c.ReportID, c.LinkCollection));
            }
        }

        return (values, buttons);
    }

    private static IEnumerable<ushort> Expand(bool isRange, ushort min, ushort max)
    {
        if (!isRange)
        {
            yield return min;
            yield break;
        }
        int last = Math.Min(max, min + MaxUsagesPerRange - 1);
        for (int u = min; u <= last; u++)
            yield return (ushort)u;
    }
}
