namespace InputVisualizer.Core.Diagnostics;

/// <summary>What to do with one unexpected error.</summary>
public enum ErrorAction
{
    /// <summary>First time this error is seen: log it in full and tell the user.</summary>
    ShowAndLog,

    /// <summary>A repeat, and the summary interval has passed: log a one-line summary with the repeat count.</summary>
    LogSummary,

    /// <summary>A repeat within the interval: count it, nothing else.</summary>
    Suppress,
}

/// <summary>
/// Decides how loudly to report an unexpected UI error.
/// <para>
/// An error in layout or rendering repeats on every pass, many times a second. Showing a dialog for each one
/// was how a single bad style crashed the app: each modal dialog runs a nested message loop, the loop lays the
/// window out again, the same error is raised inside the previous one's handler, and the nesting grew until the
/// stack overflowed (0xC00000FD). So each distinct error is shown once per run and logged in full once; repeats
/// only produce a periodic one-line summary. The caller must also never open a dialog while one is open.
/// </para>
/// </summary>
public sealed class ErrorThrottle(long summaryIntervalMs = 10_000)
{
    private sealed class Entry
    {
        public long LastLoggedMs;
        public int SuppressedSinceLog;
        public long Total;
    }

    private readonly Dictionary<string, Entry> _seen = new(StringComparer.Ordinal);

    // Bound the dictionary: a stream of ever-different messages must not grow memory without limit.
    internal const int MaxDistinctErrors = 200;

    /// <summary>
    /// Records one occurrence of the error identified by <paramref name="key"/> (type and message).
    /// <paramref name="repeatsSinceLastLog"/> is set for <see cref="ErrorAction.LogSummary"/>: how many were
    /// suppressed since the previous log line for this error.
    /// </summary>
    public ErrorAction Report(string key, long nowMs, out int repeatsSinceLastLog)
    {
        repeatsSinceLastLog = 0;
        if (!_seen.TryGetValue(key, out var entry))
        {
            if (_seen.Count >= MaxDistinctErrors)
                return ErrorAction.Suppress;
            _seen[key] = new Entry { LastLoggedMs = nowMs, Total = 1 };
            return ErrorAction.ShowAndLog;
        }

        entry.Total++;
        entry.SuppressedSinceLog++;
        if (nowMs - entry.LastLoggedMs < summaryIntervalMs)
            return ErrorAction.Suppress;

        repeatsSinceLastLog = entry.SuppressedSinceLog;
        entry.SuppressedSinceLog = 0;
        entry.LastLoggedMs = nowMs;
        return ErrorAction.LogSummary;
    }

    /// <summary>How many times the error has occurred in total (0 if never).</summary>
    public long TotalFor(string key) => _seen.TryGetValue(key, out var entry) ? entry.Total : 0;

    /// <summary>Identity of an exception for throttling: its type and message, not its (varying) stack.</summary>
    public static string KeyFor(Exception exception) => $"{exception.GetType().FullName}: {exception.Message}";
}
