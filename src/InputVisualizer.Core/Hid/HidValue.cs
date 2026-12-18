namespace InputVisualizer.Core.Hid;

/// <summary>Turns raw HID value bits into logical values and a 0..1 position.</summary>
public static class HidValue
{
    /// <summary>
    /// Repairs the logical range a descriptor declares. Real devices get this wrong in two common ways:
    /// an unsigned 16-bit maximum written as 0xFFFF in a 2-byte signed item reads back as -1 (max &lt; min), and
    /// some descriptors leave both limits at 0. Both fall back to the unsigned range of the field.
    /// </summary>
    public static (long Min, long Max, bool IsSigned) FixRange(int logicalMin, int logicalMax, int bitSize)
    {
        uint mask = Mask(bitSize);
        if (logicalMin == logicalMax)
            return (0, mask, false);

        if (logicalMax < logicalMin)
        {
            uint uMin = (uint)logicalMin & mask;
            uint uMax = (uint)logicalMax & mask;
            return uMin < uMax ? (uMin, uMax, false) : (0, mask, false);
        }

        return (logicalMin, logicalMax, logicalMin < 0);
    }

    /// <summary>
    /// Converts the bits HidP_GetUsageValue returns into a logical value. That call does not sign-extend, so a
    /// field with a negative logical minimum has to be sign-extended here.
    /// </summary>
    public static long ToLogical(uint raw, int bitSize, bool isSigned)
    {
        int bits = ClampBits(bitSize);
        uint value = raw & Mask(bits);
        if (isSigned && bits < 64 && (value & (1u << (bits - 1))) != 0)
            return value - (1L << bits);
        return value;
    }

    /// <summary>Position of <paramref name="value"/> in the range, clamped to 0..1.</summary>
    public static double Normalize(long value, long min, long max)
    {
        if (max <= min)
            return 0;
        double position = (value - min) / (double)(max - min);
        return Math.Clamp(position, 0.0, 1.0);
    }

    private static int ClampBits(int bitSize) => Math.Clamp(bitSize, 1, 32);

    private static uint Mask(int bitSize)
    {
        int bits = ClampBits(bitSize);
        return bits == 32 ? uint.MaxValue : (1u << bits) - 1;
    }
}
