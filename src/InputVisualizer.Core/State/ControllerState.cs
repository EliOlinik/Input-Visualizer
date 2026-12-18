using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;

namespace InputVisualizer.Core.State;

/// <summary>
/// Latest values of every input of one controller, plus each axis's history. The input source writes it as
/// reports arrive; the view model reads it once per frame. Single-threaded (UI thread).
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

    /// <summary>Axis position, 0 at the logical minimum and 1 at the maximum.</summary>
    public double[] AxisPositions { get; }

    /// <summary>Axis value in logical units, as the device reported it.</summary>
    public long[] AxisValues { get; }

    /// <summary>False until the first report that carried the axis.</summary>
    public bool[] AxisHasValue { get; }

    public AxisHistory[] AxisHistories { get; }
    public bool[] Buttons { get; }

    /// <summary>Hat angle in degrees clockwise from up, null when centred.</summary>
    public int?[] HatAngles { get; }

    public long[] HatValues { get; }

    /// <summary>Reports received since the session started; the view turns it into a rate.</summary>
    public long ReportCount { get; private set; }

    public void NoteReport() => ReportCount++;

    /// <summary>Stores an axis from the raw bits of its report field.</summary>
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
        AxisValues[index] = value;
        AxisPositions[index] = position;
        AxisHasValue[index] = true;
        AxisHistories[index].Add(timeMs, (float)position);
    }

    public void SetHatRaw(int index, uint raw)
    {
        var hat = Layout.Hats[index];
        SetHat(index, HidValue.ToLogical(raw, hat.BitSize, hat.IsSigned));
    }

    public void SetHat(int index, long value)
    {
        var hat = Layout.Hats[index];
        HatValues[index] = value;
        HatAngles[index] = HatDirection.ToAngle(value, hat.Min, hat.Max);
    }

    public void SetButton(int index, bool pressed) => Buttons[index] = pressed;

    public void ClearHistory()
    {
        foreach (var history in AxisHistories)
            history.Clear();
    }
}
