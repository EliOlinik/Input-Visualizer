using System.ComponentModel;
using System.Runtime.InteropServices;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;
using Serilog;
using static InputVisualizer.Win32.NativeMethods;

namespace InputVisualizer.Win32;

/// <summary>
/// Game controller input through the Windows Raw Input API, received on a dedicated thread.
/// <para>
/// Raw Input is read-only and shared: it does not open the device for reading, so games and other tools keep
/// working, and it needs no administrator rights. <c>RIDEV_INPUTSINK</c> keeps input flowing while another
/// window (a game) has the focus; <c>RIDEV_DEVNOTIFY</c> adds plug and unplug notifications.
/// </para>
/// <para>
/// Input goes to a hidden message-only window owned by a high-priority thread that does nothing else, not to
/// the UI thread. Rendering, window dragging or a garbage collection pause on the UI thread therefore cannot
/// delay reports, bunch up their timestamps, or let the Raw Input queue overflow. Each report is timestamped
/// the moment its message is taken off the queue.
/// </para>
/// </summary>
public sealed unsafe class RawInputService : IInputService
{
    private static readonly ushort[] ControllerUsages = [HidUsages.Joystick, HidUsages.GamePad, HidUsages.MultiAxis];
    private const uint WM_STOP = WM_APP + 1;

    private readonly ManualResetEventSlim _started = new();
    private Thread? _thread;
    private Exception? _startError;
    private SynchronizationContext? _uiContext;

    // Owned by the input thread once created.
    private IntPtr _window;
    private IntPtr _className;
    private WndProc? _wndProc; // kept in a field: the native side holds only a pointer to it
    private byte[] _buffer = new byte[512];

    // Swapped by the UI thread, read by the input thread.
    private RawInputSession? _session;

    public event EventHandler? DevicesChanged;

    public void Start()
    {
        if (_thread is not null)
            throw new InvalidOperationException("Already started.");

        // Plug and unplug events are raised back on the caller's (UI) thread.
        _uiContext = SynchronizationContext.Current;
        _thread = new Thread(InputThreadMain)
        {
            Name = "Raw input",
            IsBackground = true,
            // It sleeps in GetMessage almost all the time; when a report arrives it should run at once.
            Priority = ThreadPriority.Highest,
        };
        _thread.Start();
        _started.Wait();

        if (_startError is { } error)
        {
            _thread.Join();
            _thread = null;
            throw new InvalidOperationException($"Could not start listening for controller input: {error.Message}", error);
        }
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
        RawInputSession session;
        try
        {
            var (values, buttons) = RawInputDevices.ReadUsages(preparsed);
            session = new RawInputSession(device.Handle, device.Info, preparsed, LayoutBuilder.Build(values, buttons));
        }
        catch
        {
            Marshal.FreeHGlobal(preparsed);
            throw;
        }
        Volatile.Write(ref _session, session);
        return session;
    }

    private void CloseSession()
    {
        // The session's Dispose waits for a report the input thread may be decoding right now.
        Interlocked.Exchange(ref _session, null)?.Dispose();
    }

    // ---- input thread ----

    private void InputThreadMain()
    {
        try
        {
            CreateMessageWindow();
            Register(RIDEV_INPUTSINK | RIDEV_DEVNOTIFY, _window);
        }
        catch (Exception ex)
        {
            _startError = ex;
            DestroyMessageWindow();
            _started.Set();
            return;
        }

        _started.Set();
        Log.Information("Raw input thread started");

        MSG message;
        while (GetMessageW(&message, IntPtr.Zero, 0, 0) > 0)
            DispatchMessageW(&message);

        UnregisterWindowClass();
        Log.Information("Raw input thread stopped");
    }

    private void CreateMessageWindow()
    {
        IntPtr instance = GetModuleHandleW(IntPtr.Zero);
        // Unique per instance, so a second service (or a restart) never collides with a stale class.
        _className = Marshal.StringToHGlobalUni($"InputVisualizer.RawInput.{Guid.NewGuid():N}");
        _wndProc = WindowProc;

        var windowClass = new WNDCLASSEXW
        {
            cbSize = (uint)sizeof(WNDCLASSEXW),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            lpszClassName = _className,
        };
        if (RegisterClassExW(&windowClass) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not register the input window class.");

        // A message-only window: never shown, gets no broadcasts, exists only to receive WM_INPUT.
        _window = CreateWindowExW(0, _className, IntPtr.Zero, 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, instance, IntPtr.Zero);
        if (_window == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not create the input window.");
    }

    private void DestroyMessageWindow()
    {
        if (_window != IntPtr.Zero)
        {
            DestroyWindow(_window);
            _window = IntPtr.Zero;
        }
        UnregisterWindowClass();
    }

    private void UnregisterWindowClass()
    {
        if (_className == IntPtr.Zero)
            return;
        UnregisterClassW(_className, GetModuleHandleW(IntPtr.Zero));
        Marshal.FreeHGlobal(_className);
        _className = IntPtr.Zero;
    }

    private IntPtr WindowProc(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam)
    {
        // An exception must never cross back into native code: it would take the whole process down.
        try
        {
            switch (message)
            {
                case WM_INPUT:
                    // First thing: the clock, before any decoding work.
                    OnInput(lParam, MonotonicClock.NowMs);
                    break; // still goes to DefWindowProc, which frees the input buffer

                case WM_INPUT_DEVICE_CHANGE:
                    if ((int)wParam == GIDC_REMOVAL && Volatile.Read(ref _session) is { } session && session.Handle == lParam)
                        session.MarkDisconnected();
                    RaiseDevicesChanged();
                    break;

                case WM_STOP:
                    try
                    {
                        Register(RIDEV_REMOVE, IntPtr.Zero);
                    }
                    catch (Win32Exception)
                    {
                        // Shutting down anyway; Windows drops the registration with the window.
                    }
                    DestroyWindow(hwnd);
                    _window = IntPtr.Zero;
                    return IntPtr.Zero;

                case WM_DESTROY:
                    PostQuitMessage(0);
                    return IntPtr.Zero;
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Handling input message 0x{Message:X4} failed", message);
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private void OnInput(IntPtr rawInputHandle, long arrivalMs)
    {
        var session = Volatile.Read(ref _session);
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
            session.ProcessRawHid(p + headerSize, (int)(copied - headerSize), arrivalMs);
        }
    }

    private void RaiseDevicesChanged()
    {
        if (_uiContext is { } context)
            context.Post(_ => DevicesChanged?.Invoke(this, EventArgs.Empty), null);
        else
            DevicesChanged?.Invoke(this, EventArgs.Empty);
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

    // ---- shutdown (UI thread) ----

    public void Dispose()
    {
        CloseSession();
        if (_thread is { } thread)
        {
            IntPtr window = _window;
            if (window != IntPtr.Zero)
                PostMessageW(window, WM_STOP, IntPtr.Zero, IntPtr.Zero);
            if (!thread.Join(TimeSpan.FromSeconds(2)))
                Log.Warning("The raw input thread did not stop within 2 s"); // background thread: it ends with the process
            _thread = null;
        }
        _started.Dispose();
    }
}
