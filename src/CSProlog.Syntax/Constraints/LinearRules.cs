using System.Numerics;

namespace CSProlog;

/// <summary>
/// How an expression compares with zero.
/// </summary>
internal enum LinearRelation
{
    Equal,
    NotEqual,
    AtMost,
    Below,
}

/// <summary>
/// A constraint that is not linear, and waits until enough of its variables have a value to make it so.
/// </summary>
internal abstract class WaitingRule
{
    // The variables in it, by their columns.
    public abstract IEnumerable<int> Columns { get; }

    // Looks whether there is something to know by now. False when it cannot hold. The rest of the rule, if any, goes on waiting.
    public abstract bool TryLook(LinearNet net, out WaitingRule? rest);

    // The same with other numbers for the columns.
    public abstract WaitingRule Renumber(int[] columns);

    public abstract Term ToGoal(LinearWriter writer);
}

/// <summary>
/// That a polynomial compares with zero.
/// </summary>
internal sealed class PolynomialRule(Polynomial polynomial, LinearRelation relation) : WaitingRule
{
    public override IEnumerable<int> Columns => polynomial.Columns;

    public override bool TryLook(LinearNet net, out WaitingRule? rest)
    {
        rest = null;
        var now = polynomial.Substitute(column => net.Store.Forms[column]);
        if (now.ToLinear() is { } linear)
        {
            return net.Post(linear, relation);
        }
        if (relation is LinearRelation.Equal && now.Columns.Take(2).ToArray() is [var column] && TrySolve(net.Store.IsReal, now) is { } roots)
        {
            // Of two roots an inequality may leave one.
            var possible = roots.Distinct().Where(root => net.IsPossible(LinearForm.OfColumn(column).Plus(-root))).ToArray();
            if (possible.Length < 2)
            {
                return possible.Length == 1 && net.Post(LinearForm.OfColumn(column).Plus(-possible[0]), LinearRelation.Equal);
            }
        }
        rest = new PolynomialRule(now, relation);
        return true;
    }

    public override WaitingRule Renumber(int[] columns) => new PolynomialRule(polynomial.Substitute(column => LinearForm.OfColumn(columns[column])), relation);

    public override Term ToGoal(LinearWriter writer) => writer.Compare(polynomial, relation);

    // The values for which a polynomial with one variable is zero, as far as there is a way to say them: of a square and of a single power. Over the rationals there can be none,
    // where over the reals there is one.
    private static Fraction[]? TrySolve(bool isReal, Polynomial polynomial)
    {
        var factors = new Fraction[polynomial.Degree + 1];
        foreach (var (monomial, factor) in polynomial.Terms)
        {
            factors[monomial.Degree] = factor;
        }
        var degree = polynomial.Degree;
        if (Array.TrueForAll(factors[1..^1], static factor => factor.IsZero))
        {
            return Root(-factors[0] / factors[^1], degree) is not { } root ? [] : degree % 2 == 0 ? [root, -root] : [root];
        }
        if (degree == 2)
        {
            var (a, b, c) = (factors[2], factors[1], factors[0]);
            return Root((b * b) - (4 * a * c), 2) is not { } root ? [] : [(root - b) / (2 * a), (-root - b) / (2 * a)];
        }
        return null;

        Fraction? Root(Fraction value, int degree) => value.Root(degree)
            ?? (isReal && (value.Sign > 0 || degree % 2 == 1) ? LinearNet.Rounded(value.Sign * Math.Pow(Math.Abs(value.ToNumber().ToDouble()), 1.0 / degree)) : null);
    }
}

/// <summary>
/// That something is what a function gives for some arguments.
/// </summary>
internal sealed class FunctionOfFormsRule(string name, LinearForm[] arguments, LinearForm result) : WaitingRule
{
    public override IEnumerable<int> Columns => arguments.Append(result).SelectMany(static form => form.Terms).Select(static term => term.Column).Distinct();

    public override bool TryLook(LinearNet net, out WaitingRule? rest)
    {
        rest = null;
        var now = Array.ConvertAll(arguments, net.Store.Reduce);
        var value = net.Store.Reduce(result);
        switch (name)
        {
            // Which of two forms it is can be known before what they are worth.
            case "abs" when net.SignOf(now[0]) is { } sign:
                return net.Post(LinearForm.Add(value, now[0], -sign), LinearRelation.Equal);
            case "min" or "max" when net.SignOf(LinearForm.Add(now[0], now[1], -1)) is { } order:
                return net.Post(LinearForm.Add(value, order > 0 == (name == "max") ? now[0] : now[1], -1), LinearRelation.Equal);
            case "^" when now[1].IsConstant && now[1].Constant is { IsInteger: true, Numerator: var exponent } && BigInteger.Abs(exponent) <= int.MaxValue:
                return exponent.Sign >= 0
                    ? net.Post(Polynomial.Add(Polynomial.Of(now[0]).Power((int)exponent), Polynomial.Of(value), -1), LinearRelation.Equal)
                    : net.Post(now[0], LinearRelation.NotEqual) && net.Post(Polynomial.Add(Polynomial.Of(now[0]).Power((int)-exponent) * Polynomial.Of(value), Polynomial.Of(Fraction.One), -1), LinearRelation.Equal);
            case "^" when now[0].IsConstant && value.IsConstant && ExponentOf(now[0].Constant, value.Constant) is { } known:
                return net.Post(now[1].Plus(-known), LinearRelation.Equal);
            case not ("abs" or "min" or "max") when Array.TrueForAll(now, static form => form.IsConstant):
                return net.Post(value.Plus(-net.Apply(name, Array.ConvertAll(now, static form => form.Constant))), LinearRelation.Equal);
            default:
                rest = new FunctionOfFormsRule(name, now, value);
                return true;
        }
    }

    public override WaitingRule Renumber(int[] columns) => new FunctionOfFormsRule(name, Array.ConvertAll(arguments, form => form.Renumber(columns)), result.Renumber(columns));

    public override Term ToGoal(LinearWriter writer) => new Compound("=", writer.Write(result), new Compound(name, Array.ConvertAll(arguments, writer.Write)));

    // The whole number to which one number has to be raised to give another. Null when there is none, or when any would do.
    private static Fraction? ExponentOf(Fraction basis, Fraction power)
    {
        if (basis.IsZero || power.IsZero || Fraction.Abs(basis).IsOne)
        {
            return null;
        }
        var guess = Math.Round(LogOf(power) / LogOf(basis));
        return Math.Abs(guess) <= int.MaxValue && basis.Power((int)guess) == power ? (int)guess : null;

        static double LogOf(Fraction value) => BigInteger.Log(BigInteger.Abs(value.Numerator)) - BigInteger.Log(value.Denominator);
    }
}
