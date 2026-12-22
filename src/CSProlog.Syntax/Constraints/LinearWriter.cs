using System.Numerics;

namespace CSProlog;

/// <summary>
/// Says constraints over fractions as terms.
/// </summary>
internal sealed class LinearWriter(bool isReal, Func<int, Term> variableOf)
{
    private static readonly Monomial one = new([]);

    // A number on its own: a fraction, or a float over the reals.
    public Term Write(Fraction number) => isReal ? new Float(number.ToNumber().ToDouble()) : number.ToNumber().ToTerm();

    public Term Write(LinearForm form) => this.Write(Polynomial.Of(form).Terms);

    // Variables to the left and the number to the right. There are no fractions in front of variables, and the first of them is not subtracted: X-2*Y>=3.
    public Term Compare(Polynomial polynomial, LinearRelation relation)
    {
        var first = polynomial.Terms.Where(static term => term.Key.Degree > 0).MinBy(static term => term.Key).Value;
        var scale = isReal ? Fraction.One / Fraction.Abs(first) : WithoutFractions(polynomial.Terms.Where(static term => term.Key.Degree > 0).Select(static term => term.Value));
        var isTurned = first.Sign < 0;
        var terms = polynomial.Times(isTurned ? -scale : scale).Terms;
        var number = terms.GetValueOrDefault(one);
        return new Compound(
            relation switch
            {
                LinearRelation.Equal => "=",
                LinearRelation.NotEqual => "=\\=",
                LinearRelation.AtMost => isTurned ? ">=" : "=<",
                _ => isTurned ? ">" : "<",
            },
            this.Write(terms.Where(static term => term.Key.Degree > 0)),
            this.Write(-number));
    }

    // The factor that makes numbers whole and as small as they can be without changing how they compare.
    public static Fraction WithoutFractions(IEnumerable<Fraction> factors)
    {
        var (divisor, multiple) = (BigInteger.Zero, BigInteger.One);
        foreach (var factor in factors)
        {
            divisor = BigInteger.GreatestCommonDivisor(divisor, factor.Numerator);
            multiple *= factor.Denominator / BigInteger.GreatestCommonDivisor(multiple, factor.Denominator);
        }
        return Fraction.Of(multiple, divisor);
    }

    // The products in order and the number last, unless that would begin with a minus and need not.
    private Term Write(IEnumerable<KeyValuePair<Monomial, Fraction>> terms)
    {
        var ordered = terms.OrderBy(static term => term.Key).ToList();
        if (ordered.Count == 0)
        {
            return this.Write(Fraction.Zero);
        }
        if (ordered[0].Value.Sign < 0 && ordered.FindIndex(static term => term.Value.Sign > 0) is > 0 and var positive)
        {
            var term = ordered[positive];
            ordered.RemoveAt(positive);
            ordered.Insert(0, term);
        }
        Term? sum = null;
        foreach (var (monomial, factor) in ordered)
        {
            var size = Fraction.Abs(factor);
            var product = monomial.Degree == 0 ? this.Write(size) : size.IsOne ? this.Write(monomial) : new Compound("*", this.Write(size), this.Write(monomial));
            sum = sum is not null ? new Compound(factor.Sign < 0 ? "-" : "+", sum, product)
                : factor.Sign > 0 ? product
                : monomial.Degree == 0 ? this.Write(factor)
                : size.IsOne ? new Compound("-", product) : new Compound("*", this.Write(factor), this.Write(monomial));
        }
        return sum!;
    }

    private Term Write(Monomial monomial)
    {
        Term? product = null;
        foreach (var group in monomial.Columns.GroupBy(static column => column))
        {
            var power = group.Count() == 1 ? variableOf(group.Key) : new Compound("^", variableOf(group.Key), new Integer(group.Count()));
            product = product is null ? power : new Compound("*", product, power);
        }
        return product!;
    }
}
