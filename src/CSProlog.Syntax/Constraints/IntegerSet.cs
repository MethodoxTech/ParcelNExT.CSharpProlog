using System.Numerics;

namespace CSProlog;

/// <summary>
/// A set of integers as the ranges it is made of, from below: the domain of a variable. It does not change.
/// </summary>
internal sealed class IntegerSet : IEquatable<IntegerSet>
{
    // They are apart by at least one integer, and none is empty.
    private readonly (Edge Low, Edge High)[] ranges;

    private IntegerSet(params (Edge Low, Edge High)[] ranges) => this.ranges = ranges;

    public static IntegerSet Empty { get; } = new();

    public static IntegerSet All { get; } = new((Edge.Inf, Edge.Sup));

    public static IntegerSet Truths { get; } = new((0, 1));

    public static IntegerSet Of(BigInteger value) => new((value, value));

    public static IntegerSet Of(Edge low, Edge high) => low > high ? Empty : new((low, high));

    public static IntegerSet Of(IEnumerable<BigInteger> values)
    {
        var ranges = new List<(Edge Low, Edge High)>();
        foreach (var value in values.Order())
        {
            Append(ranges, value, value);
        }
        return new([.. ranges]);
    }

    public IReadOnlyList<(Edge Low, Edge High)> Ranges => this.ranges;

    public bool IsEmpty => this.ranges.Length == 0;

    public bool IsAll => this.ranges.Length == 1 && !this.Min.IsFinite && !this.Max.IsFinite;

    public bool IsFinite => this.IsEmpty || (this.Min.IsFinite && this.Max.IsFinite);

    public bool IsSingle => this.ranges.Length == 1 && this.ranges[0].Low == this.ranges[0].High;

    // Of a set that is not empty.
    public Edge Min => this.ranges[0].Low;

    public Edge Max => this.ranges[^1].High;

    // How many integers are in it, or sup.
    public Edge Size
    {
        get
        {
            if (!this.IsFinite)
            {
                return Edge.Sup;
            }
            var size = BigInteger.Zero;
            foreach (var (low, high) in this.ranges)
            {
                size += high.Value - low.Value + 1;
            }
            return size;
        }
    }

    public bool Contains(BigInteger value) => this.Find(value) >= 0;

    // This very set when the other leaves nothing out, so that a caller can tell that nothing has changed.
    public IntegerSet Intersect(IntegerSet other)
    {
        if (this.IsAll || other.IsAll)
        {
            return other.IsAll ? this : other;
        }
        if (this.ranges.Length == 1 && other.ranges.Length == 1)
        {
            var (low, high) = this.ranges[0];
            var (otherLow, otherHigh) = other.ranges[0];
            return low >= otherLow && high <= otherHigh ? this : otherLow >= low && otherHigh <= high ? other : Of(Edge.Max(low, otherLow), Edge.Min(high, otherHigh));
        }
        var both = new List<(Edge, Edge)>();
        for (int i = 0, j = 0; i < this.ranges.Length && j < other.ranges.Length;)
        {
            var low = Edge.Max(this.ranges[i].Low, other.ranges[j].Low);
            var high = Edge.Min(this.ranges[i].High, other.ranges[j].High);
            if (low <= high)
            {
                both.Add((low, high));
            }
            if (this.ranges[i].High < other.ranges[j].High)
            {
                i++;
            }
            else
            {
                j++;
            }
        }
        var set = new IntegerSet([.. both]);
        return set.Equals(this) ? this : set;
    }

    public IntegerSet Union(IntegerSet other)
    {
        var ranges = new List<(Edge Low, Edge High)>();
        for (int i = 0, j = 0; i < this.ranges.Length || j < other.ranges.Length;)
        {
            var (low, high) = j == other.ranges.Length || (i < this.ranges.Length && this.ranges[i].Low <= other.ranges[j].Low) ? this.ranges[i++] : other.ranges[j++];
            Append(ranges, low, high);
        }
        return new([.. ranges]);
    }

    public IntegerSet Complement()
    {
        var ranges = new List<(Edge, Edge)>();
        var low = Edge.Inf;
        foreach (var range in this.ranges)
        {
            if (range.Low.IsFinite)
            {
                ranges.Add((low, range.Low - 1));
            }
            low = range.High + 1;
        }
        if (this.IsEmpty || this.Max.IsFinite)
        {
            ranges.Add((low, Edge.Sup));
        }
        return new([.. ranges]);
    }

    public IntegerSet Without(BigInteger value)
    {
        var at = this.Find(value);
        if (at < 0)
        {
            return this;
        }
        var (low, high) = this.ranges[at];
        (Edge, Edge)[] left = low == value && high == value ? [] : low == value ? [(value + 1, high)] : high == value ? [(low, value - 1)] : [(low, value - 1), (value + 1, high)];
        return new([.. this.ranges[..at], .. left, .. this.ranges[(at + 1)..]]);
    }

    public IntegerSet AtLeast(Edge low) => this.IsEmpty || this.Min >= low ? this : this.Intersect(Of(low, Edge.Sup));

    public IntegerSet AtMost(Edge high) => this.IsEmpty || this.Max <= high ? this : this.Intersect(Of(Edge.Inf, high));

    // The set of every value plus the number, and of every value turned round.
    public IntegerSet Shift(BigInteger by) => by.IsZero ? this : new(Array.ConvertAll(this.ranges, range => (range.Low + by, range.High + by)));

    public IntegerSet Negate() => new([.. this.ranges.Reverse().Select(static range => (-range.High, -range.Low))]);

    // The values one after another, of a set that is bounded on the side it begins at.
    public IEnumerable<BigInteger> Values(bool down = false)
    {
        for (var i = 0; i < this.ranges.Length; i++)
        {
            var (low, high) = this.ranges[down ? this.ranges.Length - 1 - i : i];
            if (down)
            {
                for (var value = high.Value; value >= low; value--)
                {
                    yield return value;
                }
            }
            else
            {
                for (var value = low.Value; value <= high; value++)
                {
                    yield return value;
                }
            }
        }
    }

    public bool Equals(IntegerSet? other) => other is not null && this.ranges.AsSpan().SequenceEqual(other.ranges);

    public override bool Equals(object? obj) => this.Equals(obj as IntegerSet);

    public override int GetHashCode() => this.IsEmpty ? 0 : HashCode.Combine(this.ranges.Length, this.Min, this.Max);

    // As 1..3\/5..sup, and 1..0 for the empty set.
    public Term ToTerm()
    {
        Term? term = null;
        foreach (var (low, high) in this.ranges)
        {
            var range = low == high ? low.ToTerm() : new Compound("..", low.ToTerm(), high.ToTerm());
            term = term is null ? range : new Compound("\\/", term, range);
        }
        return term ?? new Compound("..", new Integer(1), new Integer(0));
    }

    public override string ToString() => string.Join("\\/", this.ranges.Select(static range => range.Low == range.High ? range.Low.ToString() : $"{range.Low}..{range.High}"));

    // The range that holds the value, or -1.
    private int Find(BigInteger value)
    {
        var (first, last) = (0, this.ranges.Length - 1);
        while (first <= last)
        {
            var middle = (first + last) / 2;
            if (this.ranges[middle].High < value)
            {
                first = middle + 1;
            }
            else if (this.ranges[middle].Low > value)
            {
                last = middle - 1;
            }
            else
            {
                return middle;
            }
        }
        return -1;
    }

    // Adds a range that does not begin before the last one.
    private static void Append(List<(Edge Low, Edge High)> ranges, Edge low, Edge high)
    {
        if (ranges.Count > 0 && ranges[^1].High + 1 >= low)
        {
            ranges[^1] = (ranges[^1].Low, Edge.Max(ranges[^1].High, high));
        }
        else
        {
            ranges.Add((low, high));
        }
    }
}
