using System.Numerics;

namespace CSProlog;

/// <summary>
/// Parcel NExT fork: what .NET 11 does and .NET 10 does not, for building on .NET 10. See PARCELNEXT.md.
/// </summary>
internal static class DotNet10
{
    /// <summary>
    /// Converts an integer to the nearest double, ties to even. On .NET 10 the explicit conversion of a <see cref="BigInteger"/> truncates instead, so integers above 2^53 could come out one unit in the last place too small.
    /// </summary>
    public static double ToDouble(BigInteger value)
    {
        var magnitude = BigInteger.Abs(value);
        var length = (int)magnitude.GetBitLength();
        if (length <= 53)
        {
            return (double)value;
        }
        var shift = length - 53;
        var mantissa = magnitude >> shift;
        var rest = magnitude - (mantissa << shift);
        var half = BigInteger.One << (shift - 1);
        if (rest > half || (rest == half && !mantissa.IsEven))
        {
            mantissa += 1;
        }
        var result = Math.ScaleB((double)(ulong)mantissa, shift);
        return value.Sign < 0 ? -result : result;
    }
}
