using System.ComponentModel;
using System.Runtime.InteropServices;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using static InputVisualizer.Win32.NativeMethods;

namespace InputVisualizer.Win32;

/// <summary>
/// Game controller input through the Windows Raw Input API.
/// <para>
/// Raw Input is read-only and shared: it does not open the device for reading, so games and other tools keep
/// working, and it needs no administrator rights. <c>RIDEV_INPUTSINK</c> keeps input flowing while another
/// window (a game) has the focus; <c>RIDEV_DEVNOTIFY</c> adds plug and unplug notifications.
/// </para>
/// </summary>
public sealed unsafe class RawInputService : IInputService
{
    private static readonly ushort[] ControllerUsages = [HidUsages.Joystick, HidUsages.GamePad, HidUsages.MultiAxis];

    private IntPtr _window;
    private RawInputSession? _session;
    private byte[] _buffer = new byte[512];

    public event EventHandler? DevicesChanged;

    public void Start(IntPtr windowHandle)
    {
        _window = windowHandle;
        Register(RIDEV_INPUTSINK | RIDEV_DEVNOTIFY, windowHandle);
    }

    public IReadOnlyList<ControllerInfo> GetControllers() =>
        RawInputDevices.EnumerateGameControllers()
            .Select(d => d.Info)
            .DistinctBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Id, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public IControllerSession Open(ControllerInfo controller)
    {
        CloseSession();

        var device = RawInputDevices.EnumerateGameControllers()
            .FirstOrDefault(d => string.Equals(d.Info.Id, controller.Id, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"{controller.Name} is not connected.");

        IntPtr preparsed = RawInputDevices.GetPreparsedData(device.Handle);
        try
        {
            var (values, buttons) = RawInputDevices.ReadUsages(preparsed);
            var layout = LayoutBuilder.Build(values, buttons);
            _session = new RawInputSession(device.Handle, device.Info, preparsed, layout);
            return _session;
        }
        catch
        {
            Marshal.FreeHGlobal(preparsed);
            throw;
        }
    }

    public void OnWindowMessage(int message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case WM_INPUT:
                OnInput(lParam);
                break;
            case WM_INPUT_DEVICE_CHANGE:
                if ((int)wParam == GIDC_REMOVAL && _session is { } session && session.Handle == lParam)
                    session.MarkDisconnected();
                DevicesChanged?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private void OnInput(IntPtr rawInputHandle)
    {
        var session = _session;
        if (session is null)
            return;

        uint headerSize = (uint)sizeof(RAWINPUTHEADER);
        uint size = 0;
        if (GetRawInputData(rawInputHandle, RID_INPUT, null, ref size, headerSize) != 0 || size < headerSize)
            return;
        if (_buffer.Length < size)
            _buffer = new byte[Math.Max(size, _buffer.Length * 2)];

        fixed (byte* p = _buffer)
        {
            uint copied = GetRawInputData(rawInputHandle, RID_INPUT, p, ref size, headerSize);
            if (copied == uint.MaxValue || copied < headerSize)
                return;
            var header = (RAWINPUTHEADER*)p;
            // Every registered controller sends input here; only the watched one is decoded.
            if (header->dwType != RIM_TYPEHID || header->hDevice != session.Handle)
                return;
            session.ProcessRawHid(p + headerSize, (int)(copied - headerSize));
        }
    }

    private void CloseSession()
    {
        _session?.Dispose();
        _session = null;
    }

    private static void Register(uint flags, IntPtr window)
    {
        var devices = stackalloc RAWINPUTDEVICE[ControllerUsages.Length];
        for (int i = 0; i < ControllerUsages.Length; i++)
        {
            devices[i] = new RAWINPUTDEVICE
            {
                usUsagePage = HidUsages.GenericDesktopPage,
                usUsage = ControllerUsages[i],
                dwFlags = flags,
                hwndTarget = window,
            };
        }
        if (RegisterRawInputDevices(devices, (uint)ControllerUsages.Length, (uint)sizeof(RAWINPUTDEVICE)) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not register for controller input.");
    }

    public void Dispose()
    {
        CloseSession();
        if (_window != IntPtr.Zero)
        {
            try
            {
                Register(RIDEV_REMOVE, IntPtr.Zero);
            }
            catch (Win32Exception)
            {
                // Shutting down anyway; Windows drops the registration with the process.
            }
            _window = IntPtr.Zero;
        }
    }
}
