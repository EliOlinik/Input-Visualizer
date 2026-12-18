using System.Runtime.InteropServices;
using InputVisualizer.Core.Abstractions;
using InputVisualizer.Core.Models;
using InputVisualizer.Core.State;
using static InputVisualizer.Win32.NativeMethods;

namespace InputVisualizer.Win32;

/// <summary>
/// Decodes the HID reports of one controller into a <see cref="ControllerState"/>. Reports are decoded on the
/// service's input thread; <see cref="Dispose"/> comes from the UI thread. Both hold the state's lock, so the
/// preparsed data is never freed while a report is being read.
/// </summary>
internal sealed unsafe class RawInputSession : IControllerSession
{
    /// <summary>Buttons of one usage page and link collection in one report: HidP_GetUsages reads them together.</summary>
    private sealed record ButtonGroup(byte ReportId, ushort UsagePage, ushort LinkCollection, int[] Indices, Dictionary<ushort, int> IndexByUsage, int MaxUsages);

    private readonly IntPtr _preparsed;
    private readonly ButtonGroup[] _buttonGroups;
    private readonly ushort[] _usageBuffer;
    private bool _disposed;
    private volatile bool _isConnected = true;

    public RawInputSession(IntPtr handle, ControllerInfo controller, IntPtr preparsed, ControllerLayout layout)
    {
        Handle = handle;
        Controller = controller;
        _preparsed = preparsed;
        State = new ControllerState(layout);

        _buttonGroups = layout.Buttons
            .Select((b, index) => (b, index))
            .GroupBy(x => (x.b.ReportId, x.b.UsagePage, x.b.LinkCollection))
            .Select(g => new ButtonGroup(
                g.Key.ReportId, g.Key.UsagePage, g.Key.LinkCollection,
                g.Select(x => x.index).ToArray(),
                g.ToDictionary(x => x.b.Usage, x => x.index),
                (int)Math.Max(HidP_MaxUsageListLength(HidP_Input, g.Key.UsagePage, preparsed), 1)))
            .ToArray();
        _usageBuffer = new ushort[_buttonGroups.Length == 0 ? 1 : _buttonGroups.Max(g => g.MaxUsages)];
    }

    /// <summary>The Raw Input handle that input messages for this controller carry. Changes when it is replugged.</summary>
    public IntPtr Handle { get; }

    public ControllerInfo Controller { get; }
    public ControllerState State { get; }
    public bool IsConnected => _isConnected;

    public void MarkDisconnected() => _isConnected = false;

    /// <summary>Processes the RAWHID block of a WM_INPUT message: one or more reports of equal size.</summary>
    /// <param name="arrivalMs">When the message arrived, taken before any decoding work.</param>
    public void ProcessRawHid(byte* rawHid, int available, long arrivalMs)
    {
        if (available < 8)
            return;
        uint reportSize = *(uint*)rawHid;
        uint reportCount = *(uint*)(rawHid + 4);
        byte* reports = rawHid + 8;
        if (reportSize == 0 || (long)reportSize * reportCount > available - 8)
            return;

        // One lock for the whole message: the UI never sees half a report, and Dispose waits for us.
        lock (State.SyncRoot)
        {
            if (_disposed)
                return;
            for (uint i = 0; i < reportCount; i++)
                ProcessReport(reports + i * reportSize, reportSize, arrivalMs);
        }
    }

    private void ProcessReport(byte* report, uint length, long now)
    {
        // Windows puts the report id in the first byte (0 for devices without report ids). A usage only
        // appears in reports with its own id, so other reports must leave it untouched.
        byte reportId = report[0];
        var layout = State.Layout;

        for (int i = 0; i < layout.Axes.Count; i++)
        {
            var a = layout.Axes[i];
            if (a.ReportId == reportId &&
                HidP_GetUsageValue(HidP_Input, a.UsagePage, a.LinkCollection, a.Usage, out uint raw, _preparsed, report, length) == HIDP_STATUS_SUCCESS)
                State.SetAxisRaw(i, raw, now);
        }

        for (int i = 0; i < layout.Hats.Count; i++)
        {
            var h = layout.Hats[i];
            if (h.ReportId == reportId &&
                HidP_GetUsageValue(HidP_Input, h.UsagePage, h.LinkCollection, h.Usage, out uint raw, _preparsed, report, length) == HIDP_STATUS_SUCCESS)
                State.SetHatRaw(i, raw);
        }

        foreach (var group in _buttonGroups)
        {
            if (group.ReportId != reportId)
                continue;
            uint count = (uint)_usageBuffer.Length;
            int status;
            fixed (ushort* usages = _usageBuffer)
                status = HidP_GetUsages(HidP_Input, group.UsagePage, group.LinkCollection, usages, ref count, _preparsed, report, length);
            if (status != HIDP_STATUS_SUCCESS)
                continue;

            foreach (int index in group.Indices)
                State.SetButton(index, false);
            for (int u = 0; u < count; u++)
                if (group.IndexByUsage.TryGetValue(_usageBuffer[u], out int index))
                    State.SetButton(index, true);
        }

        State.NoteReport();
    }

    public void Dispose()
    {
        lock (State.SyncRoot)
        {
            if (_disposed)
                return;
            _disposed = true;
            Marshal.FreeHGlobal(_preparsed);
        }
    }
}
