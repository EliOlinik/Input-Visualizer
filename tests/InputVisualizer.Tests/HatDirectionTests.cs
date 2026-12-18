using InputVisualizer.Core.Hid;

namespace InputVisualizer.Tests;

public class HatDirectionTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 45)]
    [InlineData(2, 90)]
    [InlineData(4, 180)]
    [InlineData(7, 315)]
    public void ToAngle_EightWayHat_StepsOf45(long value, int expected) =>
        Assert.Equal(expected, HatDirection.ToAngle(value, 0, 7));

    [Theory]
    [InlineData(8)]   // the usual null state just past the range
    [InlineData(15)]  // all bits set in a 4-bit field
    [InlineData(-1)]
    public void ToAngle_OutsideRange_IsCentred(long value) =>
        Assert.Null(HatDirection.ToAngle(value, 0, 7));

    [Fact]
    public void ToAngle_OneBasedHat_ZeroIsCentred()
    {
        Assert.Null(HatDirection.ToAngle(0, 1, 8));
        Assert.Equal(0, HatDirection.ToAngle(1, 1, 8));
        Assert.Equal(270, HatDirection.ToAngle(7, 1, 8));
    }

    [Fact]
    public void ToAngle_FourWayHat_StepsOf90() =>
        Assert.Equal(new int?[] { 0, 90, 180, 270 }, Enumerable.Range(0, 4).Select(v => HatDirection.ToAngle(v, 0, 3)));

    [Fact]
    public void ToAngle_SinglePositionRange_IsCentred() => Assert.Null(HatDirection.ToAngle(0, 0, 0));

    [Theory]
    [InlineData(null, "Centre")]
    [InlineData(0, "Up")]
    [InlineData(45, "Up-right")]
    [InlineData(90, "Right")]
    [InlineData(225, "Down-left")]
    [InlineData(315, "Up-left")]
    public void ToText_NamesCompassDirections(int? angle, string expected) =>
        Assert.Equal(expected, HatDirection.ToText(angle));
}
