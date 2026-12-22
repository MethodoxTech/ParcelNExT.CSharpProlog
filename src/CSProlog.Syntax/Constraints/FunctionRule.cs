using System.Numerics;

namespace CSProlog;

/// <summary>
/// The functions of two numbers, and then of one, that an expression in a constraint can have besides sums.
/// </summary>
internal enum FdFunction
{
    Times,
    Quotient,
    FloorQuotient,
    Remainder,
    Modulo,
    Power,
    Largest,
    Smallest,
    And,
    Or,
    ExclusiveOr,
    ShiftLeft,
    ShiftRight,
    Absolute,
    HighestBit,
    LowestBit,
    BitCount,

    // The number itself, but 1 for 0; the number itself, but 1 for all below 1; and the number itself, but 0 for all below 0. What stands in for an argument
    // that a function does not take, so that a constraint that is only asked whether it holds can be false for it.
    NotZero,
    Positive,
    NotNegative,
}

/// <summary>
/// The last variable is a function of those before it.
/// </summary>
internal sealed class FunctionRule(FdFunction function) : FdRule
{
    // Up to how many combinations of arguments are gone through one by one.
    private const int ManyCombinations = 1024;

    // Numbers of more bits than this are not worked out to find a bound.
    private const int ManyBits = 1 << 16;

    public FdFunction Function => function;

    public override FdChange WakesOn => FdChange.Domain;

    public static bool IsOfOne(FdFunction function) => function >= FdFunction.Absolute;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var (x, z) = (link.Cells[0], link.Cells[^1]);
        if (link.Cells.Length == 2)
        {
            if (x.IsFixed)
            {
                return net.Fix(z, Apply(function, x.Value, default)) && net.Settle(link);
            }
            return this.OfOne(net, x, z) && (!x.IsFixed || net.Fix(z, Apply(function, x.Value, default)))
                && (!z.IsFixed || !x.Domain.IsFinite || x.Domain.Size > ManyCombinations || !x.Domain.Values().All(argument => Apply(function, argument, default) == z.Value) || net.Settle(link));
        }
        var y = link.Cells[1];
        if (x.IsFixed && y.IsFixed)
        {
            return IsWithin(function, x.Value, y.Value) && net.Fix(z, Apply(function, x.Value, y.Value)) && net.Settle(link);
        }
        if (!this.OfTwo(net, x, y, z))
        {
            return false;
        }
        if (function is FdFunction.Largest or FdFunction.Smallest && z.IsFixed && ((x.IsFixed && x.Value == z.Value) || (y.IsFixed && y.Value == z.Value)))
        {
            return net.Settle(link);
        }

        // A few combinations are gone through, which finds everything there is to find.
        if (!x.Domain.IsFinite || !y.Domain.IsFinite || x.Domain.Size * y.Domain.Size > ManyCombinations || (function is FdFunction.Power && y.Domain.Max > 4096))
        {
            return true;
        }
        var (xs, ys, zs) = (new HashSet<BigInteger>(), new HashSet<BigInteger>(), new HashSet<BigInteger>());
        var hasAll = true;
        foreach (var left in x.Domain.Values())
        {
            foreach (var right in y.Domain.Values())
            {
                if (ReferenceEquals(x, y) && left != right)
                {
                    continue;
                }
                if (IsWithin(function, left, right) && Apply(function, left, right) is var value && z.Domain.Contains(value))
                {
                    xs.Add(left);
                    ys.Add(right);
                    zs.Add(value);
                }
                else
                {
                    hasAll = false;
                }
            }
        }
        if (xs.Count == 0 || !net.Restrict(x, IntegerSet.Of(xs)) || !net.Restrict(y, IntegerSet.Of(ys)) || !net.Restrict(z, IntegerSet.Of(zs)))
        {
            return false;
        }

        // Whatever is chosen gives the one value left, or did once what cannot be chosen was gone from the only one of the two that is open.
        return !z.IsFixed || !(hasAll || x.IsFixed || y.IsFixed || ReferenceEquals(x, y)) || net.Settle(link);
    }

    // The value of the function, for arguments that it takes.
    public static BigInteger Apply(FdFunction function, BigInteger x, BigInteger y) => function switch
    {
        FdFunction.Times => x * y,
        FdFunction.Quotient => BigInteger.Divide(x, y),
        FdFunction.FloorQuotient => Arithmetic.FloorDivide(x, y),
        FdFunction.Remainder => BigInteger.Remainder(x, y),
        FdFunction.Modulo => Arithmetic.Modulo(x, y),
        FdFunction.Power => y.Sign < 0 ? x.IsOne || y.IsEven ? 1 : -1 : x.IsZero || x.IsOne ? y.IsZero ? 1 : x : BigInteger.Pow(x, y <= int.MaxValue ? (int)y : throw PrologErrors.ResourceError("memory")),
        FdFunction.Largest => BigInteger.Max(x, y),
        FdFunction.Smallest => BigInteger.Min(x, y),
        FdFunction.And => x & y,
        FdFunction.Or => x | y,
        FdFunction.ExclusiveOr => x ^ y,
        FdFunction.ShiftLeft => Shift(x, y),
        FdFunction.ShiftRight => Shift(x, -y),
        FdFunction.Absolute => BigInteger.Abs(x),
        FdFunction.HighestBit => x.GetBitLength() - 1,
        FdFunction.LowestBit => BigInteger.TrailingZeroCount(x),
        FdFunction.BitCount => BigInteger.PopCount(x),
        FdFunction.NotZero => x.IsZero ? 1 : x,
        FdFunction.Positive => BigInteger.Max(x, 1),
        FdFunction.NotNegative => BigInteger.Max(x, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(function)),
    };

    // Whether the function takes the arguments. A division takes no 0 and a power nothing that would give a fraction.
    public static bool IsWithin(FdFunction function, BigInteger x, BigInteger y) => function switch
    {
        FdFunction.Quotient or FdFunction.FloorQuotient or FdFunction.Remainder or FdFunction.Modulo => !y.IsZero,
        FdFunction.Power => y.Sign >= 0 || BigInteger.Abs(x).IsOne,
        _ => true,
    };

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
    {
        var name = function switch
        {
            FdFunction.Times => "*",
            FdFunction.Quotient => "//",
            FdFunction.FloorQuotient => "div",
            FdFunction.Remainder => "rem",
            FdFunction.Modulo => "mod",
            FdFunction.Power => "^",
            FdFunction.Largest => "max",
            FdFunction.Smallest => "min",
            FdFunction.And => "/\\",
            FdFunction.Or => "\\/",
            FdFunction.ExclusiveOr => "xor",
            FdFunction.ShiftLeft => "<<",
            FdFunction.ShiftRight => ">>",
            FdFunction.Absolute => "abs",
            FdFunction.HighestBit => "msb",
            FdFunction.LowestBit => "lsb",
            FdFunction.BitCount => "popcount",
            _ => null,
        };
        Term value = function switch
        {
            FdFunction.NotZero => new Compound("max", new Compound("abs", arguments[0]), new Integer(1)),
            FdFunction.Positive => new Compound("max", arguments[0], new Integer(1)),
            FdFunction.NotNegative => new Compound("max", arguments[0], new Integer(0)),
            _ => new Compound(name!, arguments[..^1]),
        };
        return function is FdFunction.NotZero ? Goal("#=", value, new Compound("abs", arguments[1])) : Goal("#=", value, arguments[^1]);
    }

    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddFunction(function, cells);

    private bool OfOne(FdNet net, FdCell x, FdCell z)
    {
        switch (function)
        {
            case FdFunction.Absolute:
                var above = x.Domain.AtLeast(0);
                return net.Restrict(z, above.Union(x.Domain.AtMost(0).Negate())) && net.Restrict(x, z.Domain.Union(z.Domain.Negate()));
            case FdFunction.NotZero:
                return net.Restrict(z, x.Domain.Contains(0) ? x.Domain.Without(0).Union(IntegerSet.Of(1)) : x.Domain)
                    && net.Restrict(x, z.Domain.Contains(1) ? z.Domain.Union(IntegerSet.Of(0)) : z.Domain);
            case FdFunction.Positive or FdFunction.NotNegative:
                var floor = function is FdFunction.Positive ? BigInteger.One : BigInteger.Zero;
                return net.Restrict(z, x.Domain.Min >= floor ? x.Domain : x.Domain.AtLeast(floor).Union(IntegerSet.Of(floor)))
                    && net.Restrict(x, z.Domain.Contains(floor) ? z.Domain.Union(IntegerSet.Of(Edge.Inf, floor)) : z.Domain);
        }
        if (x.Domain.IsFinite && x.Domain.Size <= ManyCombinations)
        {
            var (xs, zs) = (new List<BigInteger>(), new List<BigInteger>());
            foreach (var argument in x.Domain.Values())
            {
                if (Apply(function, argument, default) is var value && z.Domain.Contains(value))
                {
                    xs.Add(argument);
                    zs.Add(value);
                }
            }
            return xs.Count > 0 && net.Restrict(x, IntegerSet.Of(xs)) && net.Restrict(z, IntegerSet.Of(zs));
        }

        // A number with its highest bit in place n is from 2^n to below 2^(n+1). It has no more bits set than that, and its lowest is not above it.
        var high = x.Domain.Max.IsFinite ? (Edge)(x.Domain.Max.Value.GetBitLength() - 1) : Edge.Sup;
        if (!net.AtLeast(z, function is FdFunction.HighestBit ? x.Domain.Min.Value.GetBitLength() - 1 : 0) || !net.AtMost(z, function is FdFunction.BitCount ? high + 1 : high))
        {
            return false;
        }
        return z.Domain.Min >= ManyBits
            || (function is FdFunction.HighestBit
                ? net.AtLeast(x, BigInteger.One << (int)z.Domain.Min.Value) && (z.Domain.Max >= ManyBits || net.AtMost(x, (BigInteger.One << ((int)z.Domain.Max.Value + 1)) - 1))
                : net.AtLeast(x, function is FdFunction.LowestBit ? BigInteger.One << (int)z.Domain.Min.Value : (BigInteger.One << (int)z.Domain.Min.Value) - 1));
    }

    private bool OfTwo(FdNet net, FdCell x, FdCell y, FdCell z)
    {
        switch (function)
        {
            case FdFunction.Times:
                return Times(net, x, y, z);
            case FdFunction.Quotient or FdFunction.FloorQuotient:
                return net.Remove(y, 0) && this.Divide(net, x, y, z);
            case FdFunction.Remainder or FdFunction.Modulo:
                return net.Remove(y, 0) && this.Remain(net, x, y, z);
            case FdFunction.Power:
                return Power(net, x, y, z);
            case FdFunction.Largest:
                // When one of them cannot be the largest the other one is.
                return net.AtLeast(z, Edge.Max(x.Domain.Min, y.Domain.Min)) && net.AtMost(z, Edge.Max(x.Domain.Max, y.Domain.Max)) && net.AtMost(x, z.Domain.Max) && net.AtMost(y, z.Domain.Max)
                    && (x.Domain.Max >= z.Domain.Min || Same(net, y, z)) && (y.Domain.Max >= z.Domain.Min || Same(net, x, z));
            case FdFunction.Smallest:
                return net.AtMost(z, Edge.Min(x.Domain.Max, y.Domain.Max)) && net.AtLeast(z, Edge.Min(x.Domain.Min, y.Domain.Min)) && net.AtLeast(x, z.Domain.Min) && net.AtLeast(y, z.Domain.Min)
                    && (x.Domain.Min <= z.Domain.Max || Same(net, y, z)) && (y.Domain.Min <= z.Domain.Max || Same(net, x, z));
            case FdFunction.And or FdFunction.Or or FdFunction.ExclusiveOr:
                if (x.Domain.Min.Sign < 0 || y.Domain.Min.Sign < 0)
                {
                    return true;
                }
                var (large, small) = (Edge.Max(x.Domain.Max, y.Domain.Max), Edge.Min(x.Domain.Max, y.Domain.Max));
                var full = large.IsFinite ? (BigInteger.One << (int)large.Value.GetBitLength()) - 1 : Edge.Sup;
                return net.AtLeast(z, function is FdFunction.Or ? Edge.Max(x.Domain.Min, y.Domain.Min) : 0) && net.AtMost(z, function is FdFunction.And ? small : full);
            default:
                // A shift is by a number of places that is known, or else little is said until it is.
                if (!y.IsFixed || BigInteger.Abs(y.Value) > ManyBits)
                {
                    return x.Domain.Min.Sign < 0 || net.AtLeast(z, 0);
                }
                var places = (int)(function is FdFunction.ShiftLeft ? y.Value : -y.Value);
                var unit = BigInteger.One << Math.Abs(places);
                return places >= 0
                    ? net.AtLeast(z, x.Domain.Min * unit) && net.AtMost(z, x.Domain.Max * unit) && net.AtLeast(x, z.Domain.Min.CeilingDivide(unit)) && net.AtMost(x, z.Domain.Max.FloorDivide(unit))
                    : net.AtLeast(z, x.Domain.Min.FloorDivide(unit)) && net.AtMost(z, x.Domain.Max.FloorDivide(unit)) && net.AtLeast(x, z.Domain.Min * unit) && net.AtMost(x, (z.Domain.Max * unit) + (unit - 1));
        }
    }

    private static bool Same(FdNet net, FdCell one, FdCell other) => net.Restrict(one, other.Domain) && net.Restrict(other, one.Domain);

    private static bool Times(FdNet net, FdCell x, FdCell y, FdCell z)
    {
        if (ReferenceEquals(x, y))
        {
            // z = x * x, so x is one of the roots, or between them and none of what is nearer to 0.
            if (!net.AtLeast(z, 0) || !net.AtMost(z, Edge.Max(x.Domain.Min * x.Domain.Min, x.Domain.Max * x.Domain.Max)))
            {
                return false;
            }
            var largest = z.Domain.Max.IsFinite ? (Edge)Root(z.Domain.Max.Value) : Edge.Sup;
            var least = z.Domain.Min.Value.IsZero ? BigInteger.Zero : Root(z.Domain.Min.Value - 1) + 1;
            return net.Restrict(x, IntegerSet.Of(-largest, -least).Union(IntegerSet.Of(least, largest)))
                && (x.Domain.Min.Sign <= 0 || net.AtLeast(z, x.Domain.Min * x.Domain.Min)) && (x.Domain.Max.Sign >= 0 || net.AtLeast(z, x.Domain.Max * x.Domain.Max))
                && (!x.IsFixed || net.Fix(z, x.Value * x.Value));
        }
        var corners = (ReadOnlySpan<Edge>)[x.Domain.Min * y.Domain.Min, x.Domain.Min * y.Domain.Max, x.Domain.Max * y.Domain.Min, x.Domain.Max * y.Domain.Max];
        return net.AtLeast(z, Edge.Min(Edge.Min(corners[0], corners[1]), Edge.Min(corners[2], corners[3])))
            && net.AtMost(z, Edge.Max(Edge.Max(corners[0], corners[1]), Edge.Max(corners[2], corners[3])))
            && Factor(net, x, y, z) && Factor(net, y, x, z);
    }

    // What x can be when x * y = z.
    private static bool Factor(FdNet net, FdCell x, FdCell y, FdCell z)
    {
        if (y.IsFixed)
        {
            return y.Value.IsZero || (y.Value.Sign > 0
                ? net.AtLeast(x, z.Domain.Min.CeilingDivide(y.Value)) && net.AtMost(x, z.Domain.Max.FloorDivide(y.Value))
                : net.AtLeast(x, z.Domain.Max.CeilingDivide(y.Value)) && net.AtMost(x, z.Domain.Min.FloorDivide(y.Value)));
        }
        if (z.Domain.Contains(0))
        {
            if (y.Domain.Contains(0))
            {
                return true;
            }
        }
        else if (!net.Remove(x, 0) || !net.Remove(y, 0))
        {
            return false;
        }

        // The parts of y above and below 0, neither of which x can be divided by past the end nearest to 0.
        var domain = IntegerSet.Empty;
        foreach (var side in (ReadOnlySpan<IntegerSet>)[y.Domain.AtLeast(1), y.Domain.AtMost(-1)])
        {
            if (!side.IsEmpty)
            {
                var (low, high) = (Edge.Sup, Edge.Inf);
                foreach (var divisor in (ReadOnlySpan<Edge>)[side.Min, side.Max])
                {
                    foreach (var product in (ReadOnlySpan<Edge>)[z.Domain.Min, z.Domain.Max])
                    {
                        // Dividing by something without an end leaves as little as there is on the same side of 0.
                        var isUp = product.Sign * divisor.Sign > 0;
                        var (down, up) = divisor.IsFinite ? (product.CeilingDivide(divisor.Value), product.FloorDivide(divisor.Value)) : product.Sign == 0 ? (Edge.Zero, Edge.Zero) : isUp ? (0, 1) : (-1, 0);
                        (low, high) = (Edge.Min(low, down), Edge.Max(high, up));
                    }
                }
                domain = domain.Union(IntegerSet.Of(low, high));
            }
        }
        return y.Domain.Contains(0) || net.Restrict(x, domain);
    }

    private bool Divide(FdNet net, FdCell x, FdCell y, FdCell z)
    {
        // The quotient is largest and smallest where the ends of x meet those ends of y that are nearest to 0 on either side, or farthest from it.
        var (low, high) = (Edge.Sup, Edge.Inf);
        foreach (var divisor in Divisors(y.Domain))
        {
            foreach (var dividend in (ReadOnlySpan<Edge>)[x.Domain.Min, x.Domain.Max])
            {
                var isDown = function is FdFunction.FloorQuotient;
                var quotient = divisor.IsFinite
                    ? dividend.IsFinite ? Apply(function, dividend.Value, divisor.Value) : divisor.Sign > 0 ? dividend : -dividend
                    : isDown && dividend.Sign * divisor.Sign < 0 ? -1 : 0;
                (low, high) = (Edge.Min(low, quotient), Edge.Max(high, quotient));
            }
        }

        // An end of x on either side of 0 goes past it.
        if (x.Domain.Min.Sign <= 0 && x.Domain.Max.Sign >= 0)
        {
            (low, high) = (Edge.Min(low, 0), Edge.Max(high, 0));
        }
        if (!net.AtLeast(z, low) || !net.AtMost(z, high))
        {
            return false;
        }
        if (y.IsFixed)
        {
            // What has the quotient q: from q times the divisor on, one divisor long, on the side of it that the rounding leaves.
            var divisor = BigInteger.Abs(y.Value);
            var (from, to) = y.Value.Sign > 0 ? (z.Domain.Min, z.Domain.Max) : (-z.Domain.Max, -z.Domain.Min);
            if (function is FdFunction.FloorQuotient && y.Value.Sign < 0)
            {
                // floor(x / -d) = q is ceiling(x / d) = -q.
                return net.AtLeast(x, (from * divisor) - (divisor - 1)) && net.AtMost(x, to * divisor);
            }
            var least = (from * divisor) - (function is FdFunction.Quotient && from.Sign <= 0 ? divisor - 1 : 0);
            var most = (to * divisor) + (function is FdFunction.FloorQuotient || to.Sign >= 0 ? divisor - 1 : 0);
            return net.AtLeast(x, least) && net.AtMost(x, most);
        }

        // |x| is below (|z| + 1) * |y|.
        var limit = (Edge.Max(z.Domain.Max, -z.Domain.Min) + 1) * Edge.Max(y.Domain.Max, -y.Domain.Min);
        return net.AtLeast(x, -limit) && net.AtMost(x, limit);
    }

    private bool Remain(FdNet net, FdCell x, FdCell y, FdCell z)
    {
        // mod has the sign of the divisor, and rem of what is divided. Both are nearer to 0 than the divisor.
        var size = Edge.Max(y.Domain.Max, -y.Domain.Min) - 1;
        var (canBeBelow, canBeAbove) = function is FdFunction.Modulo ? (y.Domain.Min.Sign < 0, y.Domain.Max.Sign > 0) : (x.Domain.Min.Sign < 0, x.Domain.Max.Sign > 0);
        if (!net.AtLeast(z, canBeBelow ? -size : 0) || !net.AtMost(z, canBeAbove ? size : 0))
        {
            return false;
        }
        if (function is FdFunction.Remainder && x.Domain.IsFinite && (!net.AtLeast(z, Edge.Min(x.Domain.Min, 0)) || !net.AtMost(z, Edge.Max(x.Domain.Max, 0))))
        {
            return false;
        }
        if (!y.IsFixed)
        {
            return true;
        }

        // With a divisor that is known, an end of x whose remainder is ruled out can go, for a few steps.
        for (var i = 0; i < ManyCombinations && x.Domain.Min.IsFinite && !z.Domain.Contains(Apply(function, x.Domain.Min.Value, y.Value)); i++)
        {
            if (!net.AtLeast(x, x.Domain.Min + 1))
            {
                return false;
            }
        }
        for (var i = 0; i < ManyCombinations && x.Domain.Max.IsFinite && !z.Domain.Contains(Apply(function, x.Domain.Max.Value, y.Value)); i++)
        {
            if (!net.AtMost(x, x.Domain.Max - 1))
            {
                return false;
            }
        }
        return true;
    }

    private static bool Power(FdNet net, FdCell x, FdCell y, FdCell z)
    {
        // Below 0 only for 1 and -1.
        if (x.Domain.Min > 1 && !net.AtLeast(y, 0))
        {
            return false;
        }
        if (y.Domain.Min.Sign < 0)
        {
            return true;
        }
        if (y.IsFixed && y.Value.IsZero)
        {
            return net.Fix(z, 1);
        }
        if (y.IsFixed && y.Value <= ManyBits)
        {
            var power = (int)y.Value;
            if (power % 2 == 0)
            {
                // An even power is that of the size of x.
                if (!net.AtLeast(z, 0))
                {
                    return false;
                }
                var roots = z.Domain.Max.IsFinite ? (Edge)Arithmetic.IntegerRoot(z.Domain.Max.Value, power) : Edge.Sup;
                var nearest = z.Domain.Min.Value.IsZero ? BigInteger.Zero : Arithmetic.IntegerRoot(z.Domain.Min.Value - 1, power) + 1;
                if (!net.Restrict(x, IntegerSet.Of(-roots, -nearest).Union(IntegerSet.Of(nearest, roots))))
                {
                    return false;
                }
                var (largest, least) = (Edge.Max(x.Domain.Max, -x.Domain.Min), x.Domain.Min.Sign > 0 ? x.Domain.Min : x.Domain.Max.Sign < 0 ? -x.Domain.Max : 0);
                return net.AtLeast(z, Raise(least, power, Edge.Zero)) && net.AtMost(z, Raise(largest, power, Edge.Sup));
            }
            return net.AtLeast(z, Raise(x.Domain.Min, power, Edge.Inf)) && net.AtMost(z, Raise(x.Domain.Max, power, Edge.Sup))
                && (!z.Domain.Max.IsFinite || net.AtMost(x, FloorRoot(z.Domain.Max.Value, power))) && (!z.Domain.Min.IsFinite || net.AtLeast(x, -FloorRoot(-z.Domain.Min.Value, power)));
        }
        if (x.Domain.Min < 2)
        {
            return x.Domain.Min.Sign < 0 || net.AtLeast(z, 0);
        }

        // Both grow: with x at least 2, the power has at least as many bits as y says.
        if (!net.AtLeast(z, y.Domain.Min <= ManyBits ? Raise(x.Domain.Min, (int)y.Domain.Min.Value, Edge.Zero) : 0)
            || (y.Domain.Max <= ManyBits && !net.AtMost(z, Raise(x.Domain.Max, (int)y.Domain.Max.Value, Edge.Sup))))
        {
            return false;
        }
        if (!z.Domain.Max.IsFinite)
        {
            return true;
        }
        var most = 0;
        for (var product = x.Domain.Min.Value; product <= z.Domain.Max; product *= x.Domain.Min.Value)
        {
            most++;
        }
        if (!net.AtMost(y, most))
        {
            return false;
        }
        if (x.IsFixed)
        {
            var least = 0;
            for (var product = BigInteger.One; product < z.Domain.Min; product *= x.Value)
            {
                least++;
            }
            return net.AtLeast(y, least);
        }
        return y.Domain.Min.Sign <= 0 || net.AtMost(x, Arithmetic.IntegerRoot(z.Domain.Max.Value, y.Domain.Min.Value));
    }

    // The power of an end of a domain, unless it would be too large to be worth it.
    private static Edge Raise(Edge value, int power, Edge otherwise)
        => power == 0 ? 1
        : !value.IsFinite ? power % 2 == 0 ? Edge.Sup : value
        : value.Value.GetBitLength() * power <= ManyBits ? BigInteger.Pow(value.Value, power)
        : otherwise;

    // Of an odd power, which every number has.
    private static BigInteger FloorRoot(BigInteger value, int power)
    {
        if (value.Sign >= 0)
        {
            return Arithmetic.IntegerRoot(value, power);
        }
        var root = Arithmetic.IntegerRoot(-value, power);
        return BigInteger.Pow(root, power) == -value ? -root : -root - 1;
    }

    private static BigInteger Root(BigInteger value) => Arithmetic.IntegerRoot(value, 2);

    // The ends of a domain without 0, and what is nearest to 0 in it on either side.
    private static IEnumerable<Edge> Divisors(IntegerSet domain)
    {
        var (above, below) = (domain.AtLeast(1), domain.AtMost(-1));
        if (!above.IsEmpty)
        {
            yield return above.Min;
            yield return above.Max;
        }
        if (!below.IsEmpty)
        {
            yield return below.Min;
            yield return below.Max;
        }
    }

    private static BigInteger Shift(BigInteger value, BigInteger places)
        => BigInteger.Abs(places) <= int.MaxValue ? places.Sign >= 0 ? value << (int)places : value >> (int)-places
        : places.Sign < 0 ? value.Sign < 0 ? BigInteger.MinusOne : BigInteger.Zero
        : value.IsZero ? value : throw PrologErrors.ResourceError("memory");
}
