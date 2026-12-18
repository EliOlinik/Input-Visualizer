using InputVisualizer.Core.Hid;

namespace InputVisualizer.Tests;

public class HidValueTests
{
    [Fact]
    public void FixRange_NormalUnsigned_Unchanged() =>
        Assert.Equal((0L, 1023L, false), HidValue.FixRange(0, 1023, 10));

    [Fact]
    public void FixRange_NegativeMin_IsSigned() =>
        Assert.Equal((-32768L, 32767L, true), HidValue.FixRange(-32768, 32767, 16));

    [Fact]
    public void FixRange_UnsignedMaxReadBackAsMinusOne_UsesUnsignedRange() =>
        Assert.Equal((0L, 65535L, false), HidValue.FixRange(0, -1, 16));

    [Fact]
    public void FixRange_BothZero_UsesFullFieldRange() =>
        Assert.Equal((0L, 255L, false), HidValue.FixRange(0, 0, 8));

    [Fact]
    public void FixRange_32Bit_DoesNotOverflow() =>
        Assert.Equal((0L, (long)uint.MaxValue, false), HidValue.FixRange(0, 0, 32));

    [Theory]
    [InlineData(0x7FFFu, 16, true, 32767)]
    [InlineData(0x8000u, 16, true, -32768)]
    [InlineData(0xFFFFu, 16, true, -1)]
    [InlineData(0xFFFFu, 16, false, 65535)]
    [InlineData(0x80u, 8, true, -128)]
    [InlineData(0xFFFFFFFFu, 32, true, -1)]
    [InlineData(0x1FFu, 8, false, 255)] // bits above the field are ignored
    public void ToLogical_SignExtendsOnlySignedFields(uint raw, int bits, bool signed, long expected) =>
        Assert.Equal(expected, HidValue.ToLogical(raw, bits, signed));

    [Theory]
    [InlineData(0, 0, 1023, 0.0)]
    [InlineData(1023, 0, 1023, 1.0)]
    [InlineData(0, -100, 100, 0.5)]
    [InlineData(-200, -100, 100, 0.0)] // out of range clamps
    [InlineData(5000, 0, 1023, 1.0)]
    public void Normalize_MapsRangeToZeroOne(long value, long min, long max, double expected) =>
        Assert.Equal(expected, HidValue.Normalize(value, min, max), 6);

    [Fact]
    public void Normalize_EmptyRange_ReturnsZero() => Assert.Equal(0, HidValue.Normalize(5, 3, 3));
}
