using InputVisualizer.Core.Models;

namespace InputVisualizer.Core.Hid;

/// <summary>Classifies the usages a HID descriptor declares into axes, hats and buttons, in display order.</summary>
public static class LayoutBuilder
{
    public static ControllerLayout Build(IEnumerable<RawValueUsage> values, IEnumerable<RawButtonUsage> buttons)
    {
        var axes = new List<AxisDescriptor>();
        var hats = new List<HatDescriptor>();

        // The same usage can appear in several link collections (two sticks on one device, both with X and Y),
        // so identity includes the collection. Repeats within one collection are descriptor noise.
        var distinctValues = values
            .Where(v => v.BitSize > 0 && !IsVendorDefined(v.UsagePage))
            .DistinctBy(v => (v.UsagePage, v.Usage, v.LinkCollection))
            .OrderBy(v => v.UsagePage).ThenBy(v => v.LinkCollection).ThenBy(v => v.Usage);

        foreach (var v in distinctValues)
        {
            var (min, max, signed) = HidValue.FixRange(v.LogicalMin, v.LogicalMax, v.BitSize);
            string name = HidUsageNames.Get(v.UsagePage, v.Usage);
            if (v.UsagePage == HidUsages.GenericDesktopPage && v.Usage == HidUsages.HatSwitch)
                hats.Add(new HatDescriptor(v.UsagePage, v.Usage, name, min, max, signed, v.BitSize, v.ReportId, v.LinkCollection));
            else
                axes.Add(new AxisDescriptor(v.UsagePage, v.Usage, name, min, max, signed, v.BitSize, v.ReportId, v.LinkCollection));
        }

        var buttonList = buttons
            .Where(b => !IsVendorDefined(b.UsagePage))
            .DistinctBy(b => (b.UsagePage, b.Usage))
            .OrderBy(b => b.UsagePage == HidUsages.ButtonPage ? 0 : 1)
            .ThenBy(b => b.UsagePage).ThenBy(b => b.Usage)
            .Select(b =>
            {
                string name = HidUsageNames.Get(b.UsagePage, b.Usage);
                string label = b.UsagePage == HidUsages.ButtonPage ? b.Usage.ToString() : name;
                return new ButtonDescriptor(b.UsagePage, b.Usage, name, label, b.ReportId, b.LinkCollection);
            })
            .ToList();

        return new ControllerLayout(
            MakeNamesUnique(axes, a => a.Name, (a, n) => a with { Name = n }),
            buttonList,
            MakeNamesUnique(hats, h => h.Name, (h, n) => h with { Name = n }));
    }

    /// <summary>
    /// Vendor-defined pages (0xFF00 and up) carry device internals with no standard meaning: the Logitech G923,
    /// for one, declares eight vendor "buttons" next to its 25 numbered ones.
    /// </summary>
    internal static bool IsVendorDefined(ushort usagePage) => usagePage >= 0xFF00;

    /// <summary>Second and later items sharing a name get " 2", " 3"... so every row can be told apart.</summary>
    internal static List<T> MakeNamesUnique<T>(List<T> items, Func<T, string> getName, Func<T, string, T> rename)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var result = new List<T>(items.Count);
        foreach (var item in items)
        {
            string name = getName(item);
            int count = seen.TryGetValue(name, out var c) ? c + 1 : 1;
            seen[name] = count;
            result.Add(count == 1 ? item : rename(item, $"{name} {count}"));
        }
        return result;
    }
}
