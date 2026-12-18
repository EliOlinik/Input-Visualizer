using System.Diagnostics;

namespace InputVisualizer.Core.State;

/// <summary>Millisecond clock for input timestamps. Stopwatch based: DateTime jumps and TickCount is too coarse (~15 ms).</summary>
public static class MonotonicClock
{
    public static long NowMs => Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency;
}
