using InputVisualizer.Core.Hid;
using InputVisualizer.Core.Models;

namespace InputVisualizer.Tests;

public class LayoutBuilderTests
{
    private static RawValueUsage Value(ushort page, ushort usage, ushort link = 0, int min = 0, int max = 1023, int bits = 10, byte report = 0) =>
        new(page, usage, min, max, bits, report, link);

    private static RawButtonUsage Button(ushort usage, ushort page = HidUsages.ButtonPage) => new(page, usage, 0, 0);

    [Fact]
    public void Build_HatSwitchIsHat_OtherValuesAreAxes()
    {
        var layout = LayoutBuilder.Build([Value(1, 0x30), Value(1, 0x39, max: 7, bits: 4), Value(1, 0x31)], []);

        Assert.Equal(["X", "Y"], layout.Axes.Select(a => a.Name));
        var hat = Assert.Single(layout.Hats);
        Assert.Equal("Hat", hat.Name);
        Assert.Equal((0L, 7L), (hat.Min, hat.Max));
    }

    [Fact]
    public void Build_AxesOrderedByPageThenUsage()
    {
        var layout = LayoutBuilder.Build([Value(2, 0xBB), Value(1, 0x35), Value(1, 0x30)], []);
        Assert.Equal(["X", "Rz", "Throttle"], layout.Axes.Select(a => a.Name));
    }

    [Fact]
    public void Build_SameUsageInTwoCollections_KeepsBothWithUniqueNames()
    {
        var layout = LayoutBuilder.Build([Value(1, 0x30, link: 1), Value(1, 0x30, link: 2), Value(1, 0x36), Value(1, 0x36, link: 3)], []);

        // Grouped by collection, so each stick's axes stay together.
        Assert.Equal(["Slider", "X", "X 2", "Slider 2"], layout.Axes.Select(a => a.Name));
    }

    [Fact]
    public void Build_DuplicateUsageInSameCollection_KeptOnce()
    {
        var layout = LayoutBuilder.Build([Value(1, 0x30), Value(1, 0x30)], []);
        Assert.Single(layout.Axes);
    }

    [Fact]
    public void Build_ZeroBitValue_Ignored()
    {
        var layout = LayoutBuilder.Build([Value(1, 0x30, bits: 0)], []);
        Assert.Empty(layout.Axes);
    }

    [Fact]
    public void Build_BrokenRange_IsRepairedOnTheDescriptor()
    {
        var axis = Assert.Single(LayoutBuilder.Build([Value(1, 0x30, min: 0, max: -1, bits: 16)], []).Axes);
        Assert.Equal((0L, 65535L, false), (axis.Min, axis.Max, axis.IsSigned));
    }

    [Fact]
    public void Build_SignedRange_MarkedSigned()
    {
        var axis = Assert.Single(LayoutBuilder.Build([Value(1, 0x30, min: -512, max: 511, bits: 10)], []).Axes);
        Assert.True(axis.IsSigned);
    }

    [Fact]
    public void Build_Buttons_NumberedButtonsFirstSortedAndLabelledByNumber()
    {
        var layout = LayoutBuilder.Build([], [Button(3), Button(0x3D, page: HidUsages.GenericDesktopPage), Button(1), Button(2), Button(1)]);

        Assert.Equal(["1", "2", "3", "Start"], layout.Buttons.Select(b => b.Label));
        Assert.Equal("Button 1", layout.Buttons[0].Name);
    }

    [Fact]
    public void Build_VendorDefinedPages_Ignored()
    {
        var layout = LayoutBuilder.Build(
            [Value(1, 0x30), Value(0xFF00, 0x20), Value(0xFFFF, 0x01)],
            [Button(1), Button(2, page: 0xFF00), Button(3, page: 0xFF42)]);

        Assert.Equal(["X"], layout.Axes.Select(a => a.Name));
        Assert.Equal(["1"], layout.Buttons.Select(b => b.Label));
    }

    [Fact]
    public void Build_NothingDeclared_EmptyLayout()
    {
        var layout = LayoutBuilder.Build([], []);
        Assert.Empty(layout.Axes);
        Assert.Empty(layout.Buttons);
        Assert.Empty(layout.Hats);
    }

    [Theory]
    [InlineData(1, 0x30, "X")]
    [InlineData(1, 0x35, "Rz")]
    [InlineData(2, 0xBA, "Rudder")]
    [InlineData(9, 12, "Button 12")]
    [InlineData(0xFF00, 0x01, "Usage FF00:01")]
    public void UsageNames_KnownAndUnknown(ushort page, ushort usage, string expected) =>
        Assert.Equal(expected, HidUsageNames.Get(page, usage));
}
