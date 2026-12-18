using System.Windows.Threading;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;

namespace InputVisualizer.App.Fakes;

/// <summary>
/// Synthetic controllers for <c>--fake</c>: lets the UI be tried and screenshotted without hardware. Layouts go
/// through the real <see cref="LayoutBuilder"/>, and the values move in recognisable patterns.
/// </summary>
public sealed class FakeInputService : IInputService
{
    private const ushort GD = HidUsages.GenericDesktopPage;

    private static readonly ControllerInfo Stick = new(@"\\?\HID#FAKE_STICK", "Fake HOTAS Stick", 0x1234, 0x0001, HidUsages.Joystick);
    private static readonly ControllerInfo Pad = new(@"\\?\HID#FAKE_PAD", "Fake Gamepad", 0x1234, 0x0002, HidUsages.GamePad);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(4) };
    private FakeSession? _session;

    public FakeInputService() => _timer.Tick += (_, _) => _session?.Step(MonotonicClock.NowMs);

    public event EventHandler? DevicesChanged
    {
        add { }
        remove { }
    }

    public void Start(IntPtr windowHandle) => _timer.Start();

    public void OnWindowMessage(int message, IntPtr wParam, IntPtr lParam)
    {
    }

    public IReadOnlyList<ControllerInfo> GetControllers() => [Pad, Stick];

    public IControllerSession Open(ControllerInfo controller)
    {
        ControllerLayout layout = controller == Stick
            ? LayoutBuilder.Build(
                [Value(GD, 0x30, 0, 65535, 16), Value(GD, 0x31, 0, 65535, 16), Value(GD, 0x35, 0, 4095, 12),
                 Value(GD, 0x36, 0, 255, 8), Value(HidUsages.SimulationPage, 0xBB, 0, 1023, 10), Value(GD, HidUsages.HatSwitch, 0, 7, 4)],
                Enumerable.Range(1, 32).Select(u => new RawButtonUsage(HidUsages.ButtonPage, (ushort)u, 0, 0)))
            : LayoutBuilder.Build(
                [Value(GD, 0x30, -32768, 32767, 16), Value(GD, 0x31, -32768, 32767, 16), Value(GD, 0x33, -32768, 32767, 16),
                 Value(GD, 0x34, -32768, 32767, 16), Value(GD, 0x32, 0, 1023, 10), Value(GD, 0x35, 0, 1023, 10),
                 Value(GD, HidUsages.HatSwitch, 1, 8, 4)],
                Enumerable.Range(1, 14).Select(u => new RawButtonUsage(HidUsages.ButtonPage, (ushort)u, 0, 0)));

        _session = new FakeSession(controller, new ControllerState(layout));
        return _session;
    }

    private static RawValueUsage Value(ushort page, ushort usage, int min, int max, int bits) => new(page, usage, min, max, bits, 0, 0);

    public void Dispose() => _timer.Stop();

    private sealed class FakeSession(ControllerInfo controller, ControllerState state) : IControllerSession
    {
        private readonly long _startMs = MonotonicClock.NowMs;
        private readonly Random _random = new(1);

        public ControllerInfo Controller { get; } = controller;
        public ControllerState State { get; } = state;
        public bool IsConnected => true;

        public void Step(long now)
        {
            double t = (now - _startMs) / 1000.0;
            var axes = State.Layout.Axes;
            for (int i = 0; i < axes.Count; i++)
            {
                double position = i switch
                {
                    0 => 0.5 + 0.45 * Math.Sin(t * 1.3),                                  // smooth sweep
                    1 => 0.5 + 0.3 * Math.Sin(t * 0.7) + 0.02 * (_random.NextDouble() - 0.5), // with sensor noise
                    2 => Math.Abs(t * 0.4 % 2 - 1),                                       // triangle
                    3 => Math.Floor(t / 1.5) % 4 / 3.0,                                   // detents
                    4 => t % 6 < 1 ? 0.5 + 0.5 * Math.Sin(t * 40) : 0.5,                  // fast flicks
                    _ => 0.5 + 0.4 * Math.Sin(t * 0.3 + i),
                };
                var a = axes[i];
                long value = a.Min + (long)Math.Round(Math.Clamp(position, 0, 1) * (a.Max - a.Min));
                State.SetAxis(i, value, now);
            }

            for (int i = 0; i < State.Layout.Hats.Count; i++)
            {
                var h = State.Layout.Hats[i];
                int step = (int)(t / 0.6) % 10;
                State.SetHat(i, step < 8 ? h.Min + step : h.Max + 1); // two steps of "centred" per lap
            }

            for (int i = 0; i < State.Buttons.Length; i++)
                State.SetButton(i, ((int)(t * 4) + i * 3) % 23 == 0);

            State.NoteReport();
        }

        public void Dispose()
        {
        }
    }
}
