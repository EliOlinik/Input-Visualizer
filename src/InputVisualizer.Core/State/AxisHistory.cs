namespace InputVisualizer.Core.State;

/// <summary>One time bucket of an axis trace: the extremes seen in it and the value it ended on.</summary>
/// <param name="TimeMs">Start of the bucket.</param>
public readonly record struct HistoryPoint(long TimeMs, float Min, float Max, float Last);

/// <summary>
/// Bounded recent history of one axis, for the running graph.
/// <para>
/// Controllers can report at 1000 Hz, far more than a graph can show, so samples are folded into fixed time
/// buckets that keep their minimum and maximum: a fast flick still shows its full travel. Only buckets that
/// received a sample are stored. Many devices only report on change, so between stored buckets the value is
/// "held", which is how the graph draws it.
/// </para>
/// <para>
/// Thread-safe: the input thread adds samples while the UI thread copies windows out for drawing. Each call
/// holds a private lock for microseconds, so neither side waits noticeably.
/// </para>
/// </summary>
public sealed class AxisHistory
{
    private readonly HistoryPoint[] _ring;
    private readonly object _gate = new();
    private int _start;
    private int _count;

    /// <param name="capacity">Stored buckets. 8192 buckets of 10 ms cover over 80 s of a constantly moving axis.</param>
    public AxisHistory(int capacity = 8192, int bucketMs = 10)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(bucketMs, 1);
        _ring = new HistoryPoint[capacity];
        BucketMs = bucketMs;
    }

    public int BucketMs { get; }
    public int Capacity => _ring.Length;
    public int Count
    {
        get { lock (_gate) return _count; }
    }

    public void Add(long timeMs, float value)
    {
        long bucket = Math.DivRem(timeMs, BucketMs, out long remainder);
        if (remainder < 0)
            bucket--;
        long bucketStart = bucket * BucketMs;

        lock (_gate)
            AddLocked(bucketStart, value);
    }

    private void AddLocked(long bucketStart, float value)
    {
        if (_count > 0)
        {
            ref HistoryPoint newest = ref _ring[(_start + _count - 1) % _ring.Length];
            // Same bucket, or a clock that went backwards: fold into the newest bucket so time stays ordered.
            if (bucketStart <= newest.TimeMs)
            {
                newest = newest with
                {
                    Min = Math.Min(newest.Min, value),
                    Max = Math.Max(newest.Max, value),
                    Last = value,
                };
                return;
            }
        }

        var point = new HistoryPoint(bucketStart, value, value, value);
        if (_count < _ring.Length)
        {
            _ring[(_start + _count) % _ring.Length] = point;
            _count++;
        }
        else
        {
            _ring[_start] = point;
            _start = (_start + 1) % _ring.Length;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _start = 0;
            _count = 0;
        }
    }

    /// <summary>
    /// Copies the buckets that start at or after <paramref name="fromMs"/>, oldest first. If there are more than
    /// <paramref name="destination"/> holds, the newest ones are kept. <paramref name="valueBefore"/> is the value
    /// held just before the first copied bucket (null if nothing earlier is known), so the trace can start at the
    /// left edge.
    /// </summary>
    public int CopyWindow(long fromMs, Span<HistoryPoint> destination, out float? valueBefore)
    {
        lock (_gate)
            return CopyWindowLocked(fromMs, destination, out valueBefore);
    }

    private int CopyWindowLocked(long fromMs, Span<HistoryPoint> destination, out float? valueBefore)
    {
        int lo = 0, hi = _count;
        while (lo < hi)
        {
            int mid = (lo + hi) >>> 1;
            if (At(mid).TimeMs < fromMs)
                lo = mid + 1;
            else
                hi = mid;
        }

        int available = _count - lo;
        int copied = Math.Min(available, destination.Length);
        int first = lo + (available - copied);

        valueBefore = first > 0 ? At(first - 1).Last : null;
        for (int i = 0; i < copied; i++)
            destination[i] = At(first + i);
        return copied;
    }

    private HistoryPoint At(int index) => _ring[(_start + index) % _ring.Length];
}
