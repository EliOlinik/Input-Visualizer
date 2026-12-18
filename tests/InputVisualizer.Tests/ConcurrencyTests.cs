using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;

namespace InputVisualizer.Tests;

/// <summary>
/// The input thread writes while the UI thread reads. These run both sides at full speed at the same time;
/// before the locks existed they would throw or see torn data.
/// </summary>
public class ConcurrencyTests
{
    private static ControllerState Create() => new(LayoutBuilder.Build(
        [new RawValueUsage(1, 0x30, 0, 1000, 16, 0, 0), new RawValueUsage(1, 0x31, 0, 1000, 16, 0, 0)],
        [new RawButtonUsage(9, 1, 0, 0), new RawButtonUsage(9, 2, 0, 0)]));

    [Fact]
    public async Task Snapshot_NeverSeesHalfAReport()
    {
        // Every "report" sets both axes to the same value and both buttons to the same state, under the lock.
        // A reader must never see the two disagree.
        var state = Create();
        var snapshot = state.CreateSnapshot();
        using var stop = new CancellationTokenSource();

        var writer = Task.Run(() =>
        {
            long t = 0;
            while (!stop.IsCancellationRequested)
            {
                t++;
                lock (state.SyncRoot)
                {
                    long v = t % 1000;
                    state.SetAxis(0, v, t);
                    state.SetAxis(1, v, t);
                    state.SetButton(0, t % 2 == 0);
                    state.SetButton(1, t % 2 == 0);
                    state.NoteReport();
                }
            }
        });

        int mismatches = 0;
        var until = DateTime.UtcNow.AddMilliseconds(300);
        while (DateTime.UtcNow < until)
        {
            state.CopyTo(snapshot);
            if (snapshot.AxisValues[0] != snapshot.AxisValues[1] || snapshot.Buttons[0] != snapshot.Buttons[1])
                mismatches++;
        }
        stop.Cancel();
        await writer;

        Assert.Equal(0, mismatches);
        Assert.True(state.ReportCount > 0);
    }

    [Fact]
    public async Task History_ReadWhileWriting_AlwaysTimeOrderedAndNeverThrows()
    {
        var history = new AxisHistory(capacity: 512, bucketMs: 1);
        using var stop = new CancellationTokenSource();

        var writer = Task.Run(() =>
        {
            long t = 0;
            while (!stop.IsCancellationRequested)
                history.Add(t++, (t % 100) / 100f); // wraps the small ring many times
        });

        var buffer = new HistoryPoint[600];
        int checks = 0;
        var until = DateTime.UtcNow.AddMilliseconds(300);
        while (DateTime.UtcNow < until)
        {
            int n = history.CopyWindow(0, buffer, out _);
            for (int i = 1; i < n; i++)
                Assert.True(buffer[i].TimeMs > buffer[i - 1].TimeMs, $"out of order at {i}");
            checks++;
        }
        stop.Cancel();
        await writer;

        Assert.True(checks > 0);
        Assert.Equal(512, history.Count);
    }

    [Fact]
    public async Task ClearHistory_WhileWriting_DoesNotThrow()
    {
        var state = Create();
        using var stop = new CancellationTokenSource();
        var writer = Task.Run(() =>
        {
            long t = 0;
            while (!stop.IsCancellationRequested)
                state.SetAxis(0, t % 1000, t++);
        });

        for (int i = 0; i < 2000; i++)
            state.ClearHistory();
        stop.Cancel();
        await writer;
    }
}
