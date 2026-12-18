using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;

namespace InputVisualizer.Core.State;

/// <summary>
/// Latest values of every input of one controller, plus each axis's history.
/// <para>
/// Thread-safe. The input source writes it from its own thread as reports arrive (holding
/// <see cref="SyncRoot"/> for a whole report, so a report is applied all at once), and the UI copies it out
/// once per frame with <see cref="CopyTo"/>. The live values are internal so the UI cannot read them without
/// the lock.
/// </para>
/// </summary>
public sealed class ControllerState
{
    public ControllerState(ControllerLayout layout, int historyCapacity = 8192, int bucketMs = 10)
    {
        Layout = layout;
        AxisPositions = new double[layout.Axes.Count];
        AxisValues = new long[layout.Axes.Count];
        AxisHasValue = new bool[layout.Axes.Count];
        AxisHistories = layout.Axes.Select(_ => new AxisHistory(historyCapacity, bucketMs)).ToArray();
        Buttons = new bool[layout.Buttons.Count];
        HatAngles = new int?[layout.Hats.Count];
        HatValues = new long[layout.Hats.Count];
    }

    public ControllerLayout Layout { get; }

    /// <summary>
    /// Writers hold this across a whole report so readers never see half of one. It is re-entrant, and every
    /// public method also takes it, so a single call needs no outer lock.
    /// </summary>
    public object SyncRoot { get; } = new();

    /// <summary>Per-axis history for the graphs. Each history is thread-safe on its own.</summary>
    public AxisHistory[] AxisHistories { get; }

    /// <summary>Axis position, 0 at the logical minimum and 1 at the maximum.</summary>
    internal double[] AxisPositions { get; }

    /// <summary>Axis value in logical units, as the device reported it.</summary>
    internal long[] AxisValues { get; }

    /// <summary>False until the first report that carried the axis.</summary>
    internal bool[] AxisHasValue { get; }

    internal bool[] Buttons { get; }

    /// <summary>Hat angle in degrees clockwise from up, null when centred.</summary>
    internal int?[] HatAngles { get; }

    internal long[] HatValues { get; }

    private long _reportCount;

    /// <summary>Reports received since the session started; the view turns it into a rate.</summary>
    public long ReportCount
    {
        get { lock (SyncRoot) return _reportCount; }
    }

    public void NoteReport()
    {
        lock (SyncRoot)
            _reportCount++;
    }

    /// <summary>Stores an axis from the raw bits of its report field.</summary>
    /// <param name="timeMs">When the report arrived (<see cref="MonotonicClock"/>), not when it is processed.</param>
    public void SetAxisRaw(int index, uint raw, long timeMs)
    {
        var axis = Layout.Axes[index];
        SetAxis(index, HidValue.ToLogical(raw, axis.BitSize, axis.IsSigned), timeMs);
    }

    /// <summary>Stores an axis from its logical value.</summary>
    public void SetAxis(int index, long value, long timeMs)
    {
        var axis = Layout.Axes[index];
        double position = HidValue.Normalize(value, axis.Min, axis.Max);
        lock (SyncRoot)
        {
            AxisValues[index] = value;
            AxisPositions[index] = position;
            AxisHasValue[index] = true;
            AxisHistories[index].Add(timeMs, (float)position);
        }
    }

    public void SetHatRaw(int index, uint raw)
    {
        var hat = Layout.Hats[index];
        SetHat(index, HidValue.ToLogical(raw, hat.BitSize, hat.IsSigned));
    }

    public void SetHat(int index, long value)
    {
        var hat = Layout.Hats[index];
        int? angle = HatDirection.ToAngle(value, hat.Min, hat.Max);
        lock (SyncRoot)
        {
            HatValues[index] = value;
            HatAngles[index] = angle;
        }
    }

    public void SetButton(int index, bool pressed)
    {
        lock (SyncRoot)
            Buttons[index] = pressed;
    }

    public void ClearHistory()
    {
        lock (SyncRoot)
        {
            foreach (var history in AxisHistories)
                history.Clear();
        }
    }

    /// <summary>A snapshot sized for this layout, to reuse with <see cref="CopyTo"/> every frame.</summary>
    public ControllerSnapshot CreateSnapshot() => new(Layout.Axes.Count, Layout.Buttons.Count, Layout.Hats.Count);

    /// <summary>Copies the latest values into <paramref name="snapshot"/>, consistently (never half a report).</summary>
    public void CopyTo(ControllerSnapshot snapshot)
    {
        if (snapshot.AxisPositions.Length != AxisPositions.Length || snapshot.Buttons.Length != Buttons.Length ||
            snapshot.HatAngles.Length != HatAngles.Length)
            throw new ArgumentException("The snapshot was made for a different layout.", nameof(snapshot));

        lock (SyncRoot)
        {
            AxisPositions.CopyTo(snapshot.AxisPositions, 0);
            AxisValues.CopyTo(snapshot.AxisValues, 0);
            AxisHasValue.CopyTo(snapshot.AxisHasValue, 0);
            Buttons.CopyTo(snapshot.Buttons, 0);
            HatAngles.CopyTo(snapshot.HatAngles, 0);
            HatValues.CopyTo(snapshot.HatValues, 0);
            snapshot.ReportCount = _reportCount;
        }
    }
}

/// <summary>A point-in-time copy of a <see cref="ControllerState"/>, owned by one reader (the UI thread).</summary>
public sealed class ControllerSnapshot
{
    internal ControllerSnapshot(int axes, int buttons, int hats)
    {
        AxisPositions = new double[axes];
        AxisValues = new long[axes];
        AxisHasValue = new bool[axes];
        Buttons = new bool[buttons];
        HatAngles = new int?[hats];
        HatValues = new long[hats];
    }

    public double[] AxisPositions { get; }
    public long[] AxisValues { get; }
    public bool[] AxisHasValue { get; }
    public bool[] Buttons { get; }
    public int?[] HatAngles { get; }
    public long[] HatValues { get; }
    public long ReportCount { get; internal set; }
}
