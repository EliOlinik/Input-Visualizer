using InputVisualizer.Core.State;

namespace InputVisualizer.Tests;

public class AxisHistoryTests
{
    private static HistoryPoint[] Window(AxisHistory h, long fromMs, out float? before, int size = 64)
    {
        var buffer = new HistoryPoint[size];
        int n = h.CopyWindow(fromMs, buffer, out before);
        return buffer[..n];
    }

    [Fact]
    public void Add_SamplesInOneBucket_KeepMinMaxAndLast()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(100, 0.5f);
        h.Add(103, 0.9f);
        h.Add(105, 0.1f);
        h.Add(109, 0.4f);

        var point = Assert.Single(Window(h, 0, out _));
        Assert.Equal(new HistoryPoint(100, 0.1f, 0.9f, 0.4f), point);
    }

    [Fact]
    public void Add_SamplesInDifferentBuckets_StoredSeparatelyAtBucketStart()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(101, 0.2f);
        h.Add(155, 0.7f);

        Assert.Equal([100L, 150L], Window(h, 0, out _).Select(p => p.TimeMs));
    }

    [Fact]
    public void Add_ClockGoesBackwards_FoldsIntoNewestBucket()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(200, 0.2f);
        h.Add(150, 0.8f);

        var point = Assert.Single(Window(h, 0, out _));
        Assert.Equal(new HistoryPoint(200, 0.2f, 0.8f, 0.8f), point);
    }

    [Fact]
    public void Add_NegativeTime_FloorsToBucketBelow()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(-5, 0.3f);
        Assert.Equal(-10, Assert.Single(Window(h, long.MinValue, out _)).TimeMs);
    }

    [Fact]
    public void CopyWindow_ReturnsOnlyBucketsFromStart_AndHeldValueBefore()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(0, 0.1f);
        h.Add(100, 0.2f);
        h.Add(200, 0.3f);
        h.Add(300, 0.4f);

        var points = Window(h, 150, out float? before);

        Assert.Equal([200L, 300L], points.Select(p => p.TimeMs));
        Assert.Equal(0.2f, before);
    }

    [Fact]
    public void CopyWindow_NothingBefore_HeldValueIsNull()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(500, 0.5f);

        Window(h, 0, out float? before);
        Assert.Null(before);
    }

    [Fact]
    public void CopyWindow_AllDataOlderThanWindow_NoPointsButHeldValue()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(10, 0.6f);

        var points = Window(h, 1000, out float? before);
        Assert.Empty(points);
        Assert.Equal(0.6f, before);
    }

    [Fact]
    public void CopyWindow_DestinationTooSmall_KeepsNewestAndHoldsValueBeforeThem()
    {
        var h = new AxisHistory(bucketMs: 10);
        for (int i = 0; i < 10; i++)
            h.Add(i * 10, i / 10f);

        var points = Window(h, 0, out float? before, size: 3);

        Assert.Equal([70L, 80L, 90L], points.Select(p => p.TimeMs));
        Assert.Equal(0.6f, before);
    }

    [Fact]
    public void Add_BeyondCapacity_DropsOldest()
    {
        var h = new AxisHistory(capacity: 4, bucketMs: 10);
        for (int i = 0; i < 6; i++)
            h.Add(i * 10, i);

        Assert.Equal(4, h.Count);
        Assert.Equal([20L, 30L, 40L, 50L], Window(h, 0, out float? before).Select(p => p.TimeMs));
        Assert.Null(before);
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        var h = new AxisHistory(bucketMs: 10);
        h.Add(0, 1);
        h.Clear();

        Assert.Equal(0, h.Count);
        Assert.Empty(Window(h, 0, out float? before));
        Assert.Null(before);
    }

    [Fact]
    public void Constructor_RejectsNonsense()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AxisHistory(capacity: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new AxisHistory(bucketMs: 0));
    }
}
