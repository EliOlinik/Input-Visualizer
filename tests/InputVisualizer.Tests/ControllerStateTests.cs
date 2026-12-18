using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;

namespace InputVisualizer.Tests;

public class ControllerStateTests
{
    private static ControllerState Create() => new(LayoutBuilder.Build(
        [
            new RawValueUsage(1, 0x30, -32768, 32767, 16, 0, 0),   // signed stick axis
            new RawValueUsage(2, 0xBB, 0, -1, 16, 0, 0),           // throttle with the broken unsigned max
            new RawValueUsage(1, 0x39, 0, 7, 4, 0, 0),             // hat
        ],
        [new RawButtonUsage(9, 1, 0, 0), new RawButtonUsage(9, 2, 0, 0)]));

    [Fact]
    public void SetAxisRaw_SignedField_SignExtendsAndNormalizes()
    {
        var state = Create();
        state.SetAxisRaw(0, 0x8000, 100);

        Assert.Equal(-32768, state.AxisValues[0]);
        Assert.Equal(0, state.AxisPositions[0]);
        Assert.True(state.AxisHasValue[0]);
        Assert.False(state.AxisHasValue[1]);
    }

    [Fact]
    public void SetAxisRaw_BrokenUnsignedRange_ReadsFullTravel()
    {
        var state = Create();
        state.SetAxisRaw(1, 0xFFFF, 100);

        Assert.Equal(65535, state.AxisValues[1]);
        Assert.Equal(1.0, state.AxisPositions[1]);
    }

    [Fact]
    public void SetAxis_RecordsHistory()
    {
        var state = Create();
        state.SetAxis(0, 0, 100);
        state.SetAxis(0, 32767, 250);

        Assert.Equal(2, state.AxisHistories[0].Count);
        Assert.Equal(0, state.AxisHistories[1].Count);
    }

    [Fact]
    public void SetHatRaw_NullState_IsCentred()
    {
        var state = Create();
        state.SetHatRaw(0, 2);
        Assert.Equal(90, state.HatAngles[0]);

        state.SetHatRaw(0, 0xF);
        Assert.Null(state.HatAngles[0]);
    }

    [Fact]
    public void ClearHistory_KeepsCurrentValues()
    {
        var state = Create();
        state.SetAxis(0, 100, 10);
        state.SetButton(1, true);
        state.ClearHistory();

        Assert.Equal(0, state.AxisHistories[0].Count);
        Assert.Equal(100, state.AxisValues[0]);
        Assert.True(state.Buttons[1]);
    }

    [Fact]
    public void CopyTo_CopiesLatestValues()
    {
        var state = Create();
        state.SetAxis(0, 1000, 10);
        state.SetButton(1, true);
        state.SetHat(0, 4);
        state.NoteReport();

        var snapshot = state.CreateSnapshot();
        state.CopyTo(snapshot);

        Assert.Equal(1000, snapshot.AxisValues[0]);
        Assert.True(snapshot.AxisHasValue[0]);
        Assert.False(snapshot.AxisHasValue[1]);
        Assert.Equal([false, true], snapshot.Buttons);
        Assert.Equal(180, snapshot.HatAngles[0]);
        Assert.Equal(1, snapshot.ReportCount);
    }

    [Fact]
    public void CopyTo_SnapshotIsIndependentCopy()
    {
        var state = Create();
        var snapshot = state.CreateSnapshot();
        state.SetButton(0, true);
        state.CopyTo(snapshot);
        state.SetButton(0, false);

        Assert.True(snapshot.Buttons[0]); // unchanged until the next CopyTo
    }

    [Fact]
    public void CopyTo_SnapshotOfAnotherLayout_Rejected()
    {
        var other = new ControllerState(LayoutBuilder.Build([], [])).CreateSnapshot();
        Assert.Throws<ArgumentException>(() => Create().CopyTo(other));
    }

    [Fact]
    public void NoteReport_Counts()
    {
        var state = Create();
        state.NoteReport();
        state.NoteReport();
        Assert.Equal(2, state.ReportCount);
    }
}
