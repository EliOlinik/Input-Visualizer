using InputVisualizer.Core.Diagnostics;

namespace InputVisualizer.Tests;

public class ErrorThrottleTests
{
    [Fact]
    public void Report_FirstOccurrence_ShownAndLogged()
    {
        var throttle = new ErrorThrottle(1000);
        Assert.Equal(ErrorAction.ShowAndLog, throttle.Report("A", 0, out int repeats));
        Assert.Equal(0, repeats);
    }

    [Fact]
    public void Report_LayoutLoopRepeats_ShownOnlyOnce()
    {
        // The crash: the same layout error 39 times in about a second.
        var throttle = new ErrorThrottle(10_000);
        var actions = Enumerable.Range(0, 39).Select(i => throttle.Report("Style is not a valid Background", i * 30, out _)).ToList();

        Assert.Equal(1, actions.Count(a => a == ErrorAction.ShowAndLog));
        Assert.Equal(ErrorAction.ShowAndLog, actions[0]);
        Assert.All(actions.Skip(1), a => Assert.Equal(ErrorAction.Suppress, a));
        Assert.Equal(39, throttle.TotalFor("Style is not a valid Background"));
    }

    [Fact]
    public void Report_AfterInterval_LogsSummaryWithRepeatCount_ThenSuppressesAgain()
    {
        var throttle = new ErrorThrottle(1000);
        throttle.Report("A", 0, out _);
        throttle.Report("A", 100, out _);
        throttle.Report("A", 200, out _);

        Assert.Equal(ErrorAction.LogSummary, throttle.Report("A", 1000, out int repeats));
        Assert.Equal(3, repeats); // the two suppressed plus this one
        Assert.Equal(ErrorAction.Suppress, throttle.Report("A", 1500, out _));
        Assert.Equal(ErrorAction.LogSummary, throttle.Report("A", 2000, out repeats));
        Assert.Equal(2, repeats);
    }

    [Fact]
    public void Report_DifferentErrors_EachShownOnce()
    {
        var throttle = new ErrorThrottle(1000);
        Assert.Equal(ErrorAction.ShowAndLog, throttle.Report("A", 0, out _));
        Assert.Equal(ErrorAction.ShowAndLog, throttle.Report("B", 1, out _));
        Assert.Equal(ErrorAction.Suppress, throttle.Report("A", 2, out _));
    }

    [Fact]
    public void Report_TooManyDistinctErrors_NewOnesSuppressed()
    {
        var throttle = new ErrorThrottle(1000);
        for (int i = 0; i < ErrorThrottle.MaxDistinctErrors; i++)
            throttle.Report($"E{i}", 0, out _);

        Assert.Equal(ErrorAction.Suppress, throttle.Report("one too many", 0, out _));
        Assert.Equal(0, throttle.TotalFor("one too many"));
    }

    [Fact]
    public void KeyFor_UsesTypeAndMessage()
    {
        Assert.Equal("System.InvalidOperationException: boom", ErrorThrottle.KeyFor(new InvalidOperationException("boom")));
        Assert.NotEqual(ErrorThrottle.KeyFor(new InvalidOperationException("x")), ErrorThrottle.KeyFor(new ArgumentException("x")));
    }
}
