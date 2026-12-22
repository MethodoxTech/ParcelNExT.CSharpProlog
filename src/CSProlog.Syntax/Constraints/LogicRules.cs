using System.Numerics;

namespace CSProlog;

/// <summary>
/// The first variable is 1 when a sum compares with a limit as it says, and 0 when it does not.
/// </summary>
internal sealed class TruthOfSumRule(LinearRule sum) : FdRule
{
    private readonly LinearRule opposite = sum.Negate();

    // A single value missing from a domain can settle an equation of one variable or two.
    public override FdChange WakesOn => sum.Relation is not FdRelation.AtMost && sum.Factors.Length <= 2 ? FdChange.Domain : FdChange.Bound;

    public override (FdRule? Rule, FdCell[] Cells) Merge(FdCell[] cells)
    {
        var (own, rest) = sum.Merge(cells[1..]);
        return ReferenceEquals(own, sum) ? (this, cells) : (new TruthOfSumRule((LinearRule)own!), [cells[0], .. rest]);
    }

    public override bool Propagate(FdNet net, FdLink link)
    {
        var truth = link.Cells[0];
        var cells = link.Cells.AsSpan(1);
        if (truth.IsFixed)
        {
            return (truth.Value.IsOne ? sum : this.opposite).Propagate(net, link, cells);
        }
        return sum.IsDecided(cells) is not { } holds || (net.Fix(truth, holds ? 1 : 0) && net.Settle(link));
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => arguments[0] switch
    {
        Integer { Value.IsOne: true } => sum.ToGoal(arguments[1..]),
        Integer => this.opposite.ToGoal(arguments[1..]),
        var truth => Goal("#<==>", sum.ToGoal(arguments[1..])!, truth),
    };

    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
        => model.AddLinear(cells[1..], sum.Factors, sum.Relation, sum.Limit, [new(model.IndexOf(cells[0]), true)])
            && model.AddLinear(cells[1..], this.opposite.Factors, this.opposite.Relation, this.opposite.Limit, [new(model.IndexOf(cells[0]), false)]);
}

/// <summary>
/// The first variable is 1 when the second is in a set, and 0 when it is not.
/// </summary>
internal sealed class TruthOfMemberRule(IntegerSet set) : FdRule
{
    private readonly IntegerSet opposite = set.Complement();

    public override FdChange WakesOn => FdChange.Domain;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var (truth, x) = (link.Cells[0], link.Cells[1]);
        if (truth.IsFixed)
        {
            return net.Restrict(x, truth.Value.IsOne ? set : this.opposite) && net.Settle(link);
        }
        var both = x.Domain.Intersect(set);
        return both.IsEmpty ? net.Fix(truth, 0) && net.Settle(link)
            : !both.Equals(x.Domain) || (net.Fix(truth, 1) && net.Settle(link));
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => Goal("#<==>", Goal("in", arguments[1], set.ToTerm()), arguments[0]);

    // In one of the ranges, each of which is a truth of its own.
    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
    {
        var truth = model.IndexOf(cells[0]);
        var within = new List<FiniteDomainCondition> { new(truth, false) };
        foreach (var (low, high) in set.Ranges)
        {
            var isIn = model.NewTruth();
            within.Add(new(isIn, true));
            if (!model.AddTruthOfRange(cells[1], low, high, isIn))
            {
                return false;
            }
            model.AddClause(new(isIn, false), new(truth, true));
        }
        model.AddClause([.. within]);
        return true;
    }
}

/// <summary>
/// How two truths make a third.
/// </summary>
internal enum FdConnective
{
    And,
    Or,
    ExclusiveOr,
    Implies,
    Same,
}

/// <summary>
/// The last of three truths is what a connective makes of the first two.
/// </summary>
internal sealed class ConnectiveRule(FdConnective connective) : FdRule
{
    public override FdChange WakesOn => FdChange.Value;

    // Goes through the four cases, of which there are fewer when something is known.
    public override bool Propagate(FdNet net, FdLink link)
    {
        var (p, q, r) = (link.Cells[0], link.Cells[1], link.Cells[2]);
        Span<int> seen = stackalloc int[3];
        var ways = 0;
        for (var left = 0; left <= 1; left++)
        {
            for (var right = 0; right <= 1; right++)
            {
                var both = Apply(connective, left == 1, right == 1) ? 1 : 0;
                if (p.Domain.Contains(left) && q.Domain.Contains(right) && r.Domain.Contains(both)
                    && (!ReferenceEquals(p, q) || left == right) && (!ReferenceEquals(p, r) || left == both) && (!ReferenceEquals(q, r) || right == both))
                {
                    seen[0] |= 1 << left;
                    seen[1] |= 1 << right;
                    seen[2] |= 1 << both;
                    ways++;
                }
            }
        }
        for (var i = 0; i < 3; i++)
        {
            if (seen[i] == 0 || (seen[i] != 3 && !net.Fix(link.Cells[i], seen[i] >> 1)))
            {
                return false;
            }
        }

        // Every way that is left will do. Of three different variables that leaves one with a value, and the others do not matter to it.
        return ways != (p.IsFixed ? 1 : 2) * (q.IsFixed ? 1 : 2) * (r.IsFixed ? 1 : 2) || net.Settle(link);
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
    {
        var name = connective switch
        {
            FdConnective.And => "#/\\",
            FdConnective.Or => "#\\/",
            FdConnective.ExclusiveOr => "#\\",
            FdConnective.Implies => "#==>",
            _ => "#<==>",
        };
        var inner = Goal(name, arguments[0], arguments[1]);
        return arguments[2] switch
        {
            Integer { Value.IsOne: true } => inner,
            Integer => new Compound("#\\", inner),
            var truth => Goal("#<==>", inner, truth),
        };
    }

    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
    {
        var (p, q, r) = (model.IndexOf(cells[0]), model.IndexOf(cells[1]), model.IndexOf(cells[2]));
        for (var left = 0; left <= 1; left++)
        {
            for (var right = 0; right <= 1; right++)
            {
                model.AddClause(new(p, left == 0), new(q, right == 0), new(r, Apply(connective, left == 1, right == 1)));
            }
        }
        return true;
    }

    private static bool Apply(FdConnective connective, bool left, bool right) => connective switch
    {
        FdConnective.And => left && right,
        FdConnective.Or => left || right,
        FdConnective.ExclusiveOr => left != right,
        FdConnective.Implies => !left || right,
        _ => left == right,
    };
}

/// <summary>
/// At least one of some sums keeps its limit. The variables are those of the first sum, then those of the second, and so on.
/// </summary>
/// <param name="isPart">Whether another rule says the same of more variables, so that this one does the work and that one is what is told of.</param>
/// <param name="sums">The sums.</param>
internal sealed class AnyOfSumsRule(bool isPart, params LinearRule[] sums) : FdRule
{
    public override bool Propagate(FdNet net, FdLink link)
    {
        var (last, start) = (-1, 0);
        for (var (i, at) = (0, 0); i < sums.Length; at += sums[i++].Factors.Length)
        {
            var isDecided = sums[i].IsDecided(link.Cells.AsSpan(at, sums[i].Factors.Length));
            if (isDecided is true)
            {
                return net.Settle(link);
            }
            if (isDecided is null)
            {
                if (last >= 0)
                {
                    return true;
                }
                (last, start) = (i, at);
            }
        }

        // All others are ruled out, so this one has to.
        return last >= 0 && sums[last].Propagate(net, link, link.Cells.AsSpan(start, sums[last].Factors.Length));
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
    {
        Term? goal = null;
        if (isPart)
        {
            return goal;
        }
        foreach (var sum in sums)
        {
            var one = sum.ToGoal(arguments[..sum.Factors.Length])!;
            arguments = arguments[sum.Factors.Length..];
            goal = goal is null ? one : Goal("#\\/", goal, one);
        }
        return goal;
    }

    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
    {
        if (isPart)
        {
            return true;
        }
        var any = new List<FiniteDomainCondition>();
        var at = 0;
        foreach (var sum in sums)
        {
            var truth = model.NewTruth();
            any.Add(new(truth, true));
            if (!model.AddLinear(cells[at..(at + sum.Factors.Length)], sum.Factors, sum.Relation, sum.Limit, [new(truth, true)]))
            {
                return false;
            }
            at += sum.Factors.Length;
        }
        model.AddClause([.. any]);
        return true;
    }
}

/// <summary>
/// The first half of the variables, read as one word, does not come after the second half.
/// </summary>
internal sealed class WordOrderRule : FdRule
{
    public override FdChange WakesOn => FdChange.Bound;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var length = link.Cells.Length / 2;
        for (var i = 0; i < length; i++)
        {
            var (x, y) = (link.Cells[i], link.Cells[i + length]);
            if (ReferenceEquals(x, y))
            {
                continue;
            }
            if (!net.AtMost(x, y.Domain.Max) || !net.AtLeast(y, x.Domain.Min))
            {
                return false;
            }
            if (x.Domain.Max < y.Domain.Min)
            {
                return net.Settle(link);
            }
            if (!x.IsFixed || !y.IsFixed || x.Value != y.Value)
            {
                // The rest matters only when these are the same. When it cannot be in order, these have to differ.
                return !this.IsAfter(link.Cells, i + 1) || (net.AtMost(x, y.Domain.Max - 1) && net.AtLeast(y, x.Domain.Min + 1));
            }
        }
        return net.Settle(link);
    }

    // Whether what follows a place is out of order whatever comes.
    private bool IsAfter(FdCell[] cells, int from)
    {
        var length = cells.Length / 2;
        for (var i = from; i < length; i++)
        {
            var (x, y) = (cells[i].Domain, cells[i + length].Domain);
            if (x.Min > y.Max)
            {
                return true;
            }
            if (!x.IsSingle || !y.IsSingle || x.Min != y.Min)
            {
                return false;
            }
        }
        return false;
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
        => new Compound("lex_chain", Term.CreateList(ListOf(arguments[..(arguments.Length / 2)]), ListOf(arguments[(arguments.Length / 2)..])));

    // While all before are the same, the next is not after the other's, and is before it when it is not the same.
    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
    {
        var length = cells.Length / 2;
        FiniteDomainCondition[] isSame = [];
        BigInteger[] difference = [1, -1];
        for (var i = 0; i < length; i++)
        {
            FdCell[] pair = [cells[i], cells[i + length]];
            var next = model.NewTruth();
            if (!model.AddLinear(pair, difference, FdRelation.AtMost, 0, isSame) || !model.AddLinear(pair, difference, FdRelation.AtMost, -1, [.. isSame, new(next, false)]))
            {
                return false;
            }
            isSame = [new(next, true)];
        }
        return true;
    }
}
