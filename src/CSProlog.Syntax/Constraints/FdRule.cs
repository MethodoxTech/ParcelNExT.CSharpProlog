using System.Numerics;

namespace CSProlog;

/// <summary>
/// What is to hold between some variables. A rule knows nothing of which they are, so one object serves every copy of a constraint, and it does not change.
/// </summary>
internal abstract class FdRule
{
    // The least that has to happen to a variable for the rule to be looked at again.
    public virtual FdChange WakesOn => FdChange.Bound;

    // Whether it is looked at only when no cheaper rule is waiting.
    public virtual bool IsCostly => false;

    // Holds of nothing in particular.
    public static FdRule Always { get; } = new TrueRule();

    // Leaves the variables no value that it can see is impossible. When all of them have a value it says for certain whether it holds.
    // False when it cannot hold.
    public abstract bool Propagate(FdNet net, FdLink link);

    // The rule when some of its variables are the same one, or have a value. No rule when nothing is left of it that could fail.
    public virtual (FdRule? Rule, FdCell[] Cells) Merge(FdCell[] cells) => (this, cells);

    // The constraint as a program would write it, or null when there is nothing to say.
    public abstract Term? ToGoal(ReadOnlySpan<Term> arguments);

    // Puts the rule to a solver. False when the solver has no way to say it.
    public abstract bool Describe(FiniteDomainModel model, FdCell[] cells);

    protected static Term Goal(string name, Term left, Term right) => new Compound(name, left, right);

    protected static Term ListOf(ReadOnlySpan<Term> terms) => Term.CreateList(terms.ToArray());

    private sealed class TrueRule : FdRule
    {
        public override bool Propagate(FdNet net, FdLink link) => net.Settle(link);

        public override Term? ToGoal(ReadOnlySpan<Term> arguments) => null;

        public override bool Describe(FiniteDomainModel model, FdCell[] cells) => true;
    }
}

/// <summary>
/// How a sum compares with a number.
/// </summary>
internal enum FdRelation
{
    Equal,
    NotEqual,
    AtMost,
}

/// <summary>
/// A sum of variables, each some number of times, that is equal to, different from, or at most a limit.
/// </summary>
/// <param name="factors">How many times each variable is counted.</param>
/// <param name="relation">How the sum compares with the limit.</param>
/// <param name="limit">The limit.</param>
/// <param name="isTurned">Whether a program that wrote it would have the larger side first, as in <c>X #>= Y</c>.</param>
internal sealed class LinearRule(BigInteger[] factors, FdRelation relation, BigInteger limit, bool isTurned = false) : FdRule
{
    // Up to how many ranges a domain is copied to the other side of an equation.
    private const int ManyRanges = 64;

    public BigInteger[] Factors => factors;

    public FdRelation Relation => relation;

    public BigInteger Limit => limit;

    // Two variables whose difference or sum is given: what is missing from one is missing from the other.
    private bool IsPair => relation is FdRelation.Equal && factors.Length == 2 && BigInteger.Abs(factors[0]).IsOne && BigInteger.Abs(factors[1]).IsOne;

    public override FdChange WakesOn => relation is FdRelation.NotEqual ? FdChange.Value : this.IsPair ? FdChange.Domain : FdChange.Bound;

    public LinearRule Negate() => relation switch
    {
        FdRelation.Equal => new(factors, FdRelation.NotEqual, limit, isTurned) { IsNeverEqual = this.IsNeverEqual },
        FdRelation.NotEqual => new(factors, FdRelation.Equal, limit, isTurned) { IsNeverEqual = this.IsNeverEqual },
        _ => new(Array.ConvertAll(factors, static factor => -factor), FdRelation.AtMost, -limit - 1, !isTurned),
    };

    public override (FdRule? Rule, FdCell[] Cells) Merge(FdCell[] cells)
    {
        var isPlain = true;
        for (var i = 0; isPlain && i < cells.Length; i++)
        {
            isPlain = !cells[i].IsFixed && Array.IndexOf(cells, cells[i], 0, i) < 0;
        }
        if (isPlain && cells.Length > 0)
        {
            return (Reduce(this), cells);
        }
        var (left, sum) = (limit, new List<(FdCell Cell, BigInteger Factor)>());
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i].IsFixed)
            {
                left -= factors[i] * cells[i].Value;
            }
            else if (sum.FindIndex(term => ReferenceEquals(term.Cell, cells[i])) is >= 0 and var at)
            {
                sum[at] = (cells[i], sum[at].Factor + factors[i]);
            }
            else
            {
                sum.Add((cells[i], factors[i]));
            }
        }
        sum.RemoveAll(static term => term.Factor.IsZero);
        return (Reduce(new LinearRule([.. sum.Select(static term => term.Factor)], relation, left, isTurned)), [.. sum.Select(static term => term.Cell)]);
    }

    // Divides by what divides every factor. A limit that it does not divide is never met exactly, so 2*X #= 2*Y + 1 is known to be wrong at once.
    private static LinearRule Reduce(LinearRule rule)
    {
        var divisor = BigInteger.Zero;
        foreach (var factor in rule.Factors)
        {
            divisor = BigInteger.GreatestCommonDivisor(divisor, factor);
            if (divisor.IsOne)
            {
                return rule;
            }
        }
        return divisor.IsZero ? rule : rule.ReduceBy(divisor);
    }

    private LinearRule ReduceBy(BigInteger divisor)
    {
        var less = Array.ConvertAll(factors, factor => factor / divisor);
        return relation is FdRelation.AtMost || (limit % divisor).IsZero
            ? new(less, relation, Arithmetic.FloorDivide(limit, divisor), isTurned)
            : new(less, relation, limit) { IsNeverEqual = true };
    }

    // The sum cannot be the limit whatever the variables are.
    private bool IsNeverEqual { get; init; }

    public override bool Propagate(FdNet net, FdLink link) => this.Propagate(net, link, link.Cells);

    // Also for a rule that says when this one holds, with its other variables left out.
    public bool Propagate(FdNet net, FdLink link, ReadOnlySpan<FdCell> cells)
    {
        if (this.IsNeverEqual)
        {
            return relation is FdRelation.NotEqual && net.Settle(link);
        }
        if (relation is FdRelation.NotEqual)
        {
            return this.Differ(net, link, cells);
        }
        var (least, most) = this.Bounds(cells);
        if (least.IsOver(limit))
        {
            return false;
        }
        if (relation is FdRelation.AtMost)
        {
            return !most.IsOver(limit) && most.Endless == 0 ? net.Settle(link) : this.HoldBelow(net, cells, least);
        }
        if (most.IsUnder(limit))
        {
            return false;
        }
        if (least.Endless == 0 && most.Endless == 0 && least.Sum == most.Sum)
        {
            return net.Settle(link);
        }
        if (this.IsPair && cells[0].Domain.Ranges.Count + cells[1].Domain.Ranges.Count is > 2 and <= ManyRanges)
        {
            // factor0 * X + factor1 * Y = limit, so X is limit - Y or limit + Y, turned round when it is counted once off.
            return net.Restrict(cells[0], this.Across(cells[1].Domain, factors[0], factors[1])) && net.Restrict(cells[1], this.Across(cells[0].Domain, factors[1], factors[0]))
                && (!cells[0].IsFixed || net.Settle(link));
        }
        return this.HoldBelow(net, cells, least) && this.HoldAbove(net, cells, most);
    }

    // Whether it holds whatever comes, or cannot. Null while that is open.
    public bool? IsDecided(ReadOnlySpan<FdCell> cells)
    {
        if (this.IsNeverEqual)
        {
            return relation is FdRelation.NotEqual;
        }
        var (least, most) = this.Bounds(cells);
        if (relation is FdRelation.AtMost)
        {
            return most.Endless == 0 && !most.IsOver(limit) ? true : least.IsOver(limit) ? false : null;
        }
        bool? isEqual = least.IsOver(limit) || most.IsUnder(limit) ? false : null;
        if (isEqual is null)
        {
            var (open, rest, count) = (-1, limit, 0);
            for (var i = 0; i < cells.Length; i++)
            {
                if (cells[i].IsFixed)
                {
                    rest -= factors[i] * cells[i].Value;
                }
                else
                {
                    (open, count) = (i, count + 1);
                }
            }
            isEqual = count switch
            {
                0 => rest.IsZero,
                1 => (rest % factors[open]).IsZero && cells[open].Domain.Contains(rest / factors[open]) ? null : false,
                2 when this.IsPair && cells[0].Domain.Intersect(this.Across(cells[1].Domain, factors[0], factors[1])).IsEmpty => false,
                _ => null,
            };
        }
        return relation is FdRelation.NotEqual ? !isEqual : isEqual;
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
    {
        // What is taken away goes to the other side, and the side with more on it, or else the one that a program had first, comes first.
        var (plus, minus) = (new List<Term>(), new List<Term>());
        for (var i = 0; i < arguments.Length; i++)
        {
            var many = BigInteger.Abs(factors[i]);
            (factors[i].Sign > 0 ? plus : minus).Add(many.IsOne ? arguments[i] : new Compound("*", new Integer(many), arguments[i]));
        }
        var isStrict = relation is FdRelation.AtMost && limit == -1 && plus.Count > 0 && minus.Count > 0;
        var constant = isStrict ? BigInteger.Zero : limit;
        if (constant.Sign > 0 || (minus.Count == 0 && !constant.IsZero) || (minus.Count == 0 && plus.Count > 0))
        {
            minus.Add(new Integer(constant));
        }
        else if (constant.Sign < 0)
        {
            plus.Add(new Integer(-constant));
        }
        var (left, right) = (Sum(plus), Sum(minus));
        var turned = relation is FdRelation.AtMost ? isTurned : minus.Count > plus.Count || (minus.Count == plus.Count && isTurned);
        var name = relation switch
        {
            FdRelation.Equal => "#=",
            FdRelation.NotEqual => "#\\=",
            _ => isStrict ? turned ? "#>" : "#<" : turned ? "#>=" : "#=<",
        };
        return turned ? Goal(name, right, left) : Goal(name, left, right);

        static Term Sum(List<Term> terms) => terms.Count == 0 ? new Integer(BigInteger.Zero) : terms.Aggregate(static (sum, term) => new Compound("+", sum, term));
    }

    // One that is never equal has been settled, or has failed, when it was first looked at.
    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddLinear(cells, factors, relation, limit, null);

    // The other variable's values as this one's: (limit - other's factor * value) / own factor.
    private IntegerSet Across(IntegerSet domain, BigInteger own, BigInteger other) => (own.Sign == other.Sign ? domain.Negate() : domain).Shift(own.Sign > 0 ? limit : -limit);

    private bool Differ(FdNet net, FdLink link, ReadOnlySpan<FdCell> cells)
    {
        var (open, rest) = (-1, limit);
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i].IsFixed)
            {
                rest -= factors[i] * cells[i].Value;
            }
            else if (open >= 0)
            {
                return this.IsDecided(cells) is not true || net.Settle(link);
            }
            else
            {
                open = i;
            }
        }
        return open < 0 ? !rest.IsZero && net.Settle(link)
            : (!(rest % factors[open]).IsZero || net.Remove(cells[open], rest / factors[open])) && net.Settle(link);
    }

    // No term can be more than what is left when the others are as small as they get.
    private bool HoldBelow(FdNet net, ReadOnlySpan<FdCell> cells, Total least)
    {
        if (least.Endless > 1)
        {
            return true;
        }
        for (var i = 0; i < cells.Length; i++)
        {
            var own = least.Parts[i];
            if (least.Endless == 1 && own.IsFinite)
            {
                continue;
            }
            Edge room = limit - (own.IsFinite ? least.Sum - own.Value : least.Sum);
            if (factors[i].Sign > 0 ? !net.AtMost(cells[i], room.FloorDivide(factors[i])) : !net.AtLeast(cells[i], room.CeilingDivide(factors[i])))
            {
                return false;
            }
        }
        return true;
    }

    // And none can be less than what is needed when they are as large as they get.
    private bool HoldAbove(FdNet net, ReadOnlySpan<FdCell> cells, Total most)
    {
        if (most.Endless > 1)
        {
            return true;
        }
        for (var i = 0; i < cells.Length; i++)
        {
            // As it was when the sum was made: the domain may have been cut down since.
            var own = most.Parts[i];
            if (most.Endless == 1 && own.IsFinite)
            {
                continue;
            }
            Edge need = limit - (own.IsFinite ? most.Sum - own.Value : most.Sum);
            if (factors[i].Sign > 0 ? !net.AtLeast(cells[i], need.CeilingDivide(factors[i])) : !net.AtMost(cells[i], need.FloorDivide(factors[i])))
            {
                return false;
            }
        }
        return true;
    }

    private (Total Least, Total Most) Bounds(ReadOnlySpan<FdCell> cells)
    {
        var (least, most) = (new Total(cells.Length), new Total(cells.Length));
        for (var i = 0; i < cells.Length; i++)
        {
            least.Add(i, Extreme(cells[i], factors[i], largest: false));
            most.Add(i, Extreme(cells[i], factors[i], largest: true));
        }
        return (least, most);
    }

    private static Edge Extreme(FdCell cell, BigInteger factor, bool largest) => (largest == factor.Sign > 0 ? cell.Domain.Max : cell.Domain.Min) * factor;

    // A sum of ends of domains: what the finite ones come to, and how many have no end.
    private sealed class Total(int count)
    {
        public Edge[] Parts { get; } = new Edge[count];

        public BigInteger Sum { get; private set; }

        public int Endless { get; private set; }

        public void Add(int index, Edge part)
        {
            this.Parts[index] = part;
            if (part.IsFinite)
            {
                this.Sum += part.Value;
            }
            else
            {
                this.Endless++;
            }
        }

        public bool IsOver(BigInteger limit) => this.Endless == 0 && this.Sum > limit;

        public bool IsUnder(BigInteger limit) => this.Endless == 0 && this.Sum < limit;
    }
}
