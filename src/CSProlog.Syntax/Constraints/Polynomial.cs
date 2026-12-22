namespace CSProlog;

/// <summary>
/// Some variables multiplied with one another. A variable is told by the number of its column, and is there as often as it is a factor.
/// </summary>
internal readonly struct Monomial(int[] columns) : IEquatable<Monomial>, IComparable<Monomial>
{
    // From low to high. The product of nothing is 1.
    public int[] Columns => columns;

    public int Degree => columns.Length;

    public static Monomial operator *(Monomial x, Monomial y)
    {
        int[] both = [.. x.Columns, .. y.Columns];
        Array.Sort(both);
        return new(both);
    }

    public bool Equals(Monomial other) => columns.AsSpan().SequenceEqual(other.Columns);

    public override bool Equals(object? obj) => obj is Monomial other && this.Equals(other);

    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (var column in columns)
        {
            hash.Add(column);
        }
        return hash.ToHashCode();
    }

    // The higher degree first.
    public int CompareTo(Monomial other) => columns.Length != other.Columns.Length ? other.Columns.Length.CompareTo(columns.Length) : columns.AsSpan().SequenceCompareTo(other.Columns);
}

/// <summary>
/// A sum of products of variables, each some number of times. An equation says that it is zero.
/// </summary>
internal sealed class Polynomial(Dictionary<Monomial, Fraction> terms)
{
    // Past this many terms a power is not multiplied out.
    private const int MaxTerms = 10_000;

    public IReadOnlyDictionary<Monomial, Fraction> Terms => terms;

    public int Degree => terms.Count == 0 ? 0 : terms.Keys.Max(static monomial => monomial.Degree);

    public IEnumerable<int> Columns => terms.Keys.SelectMany(static monomial => monomial.Columns).Distinct();

    // The number that it is, when there is no variable in it.
    public Fraction? Constant => this.Degree == 0 ? terms.Values.FirstOrDefault() : null;

    public static Polynomial Of(Fraction number) => new(number.IsZero ? [] : new() { [new([])] = number });

    public static Polynomial OfColumn(int column) => new(new() { [new([column])] = Fraction.One });

    public static Polynomial Of(LinearForm form)
    {
        var sum = new Dictionary<Monomial, Fraction>();
        foreach (var (column, factor) in form.Terms)
        {
            sum.Add(new([column]), factor);
        }
        if (!form.Constant.IsZero)
        {
            sum.Add(new([]), form.Constant);
        }
        return new(sum);
    }

    // x + factor * y.
    public static Polynomial Add(Polynomial x, Polynomial y, Fraction factor)
    {
        var sum = new Dictionary<Monomial, Fraction>(x.Terms);
        foreach (var (monomial, own) in y.Terms)
        {
            AddTo(sum, monomial, factor * own);
        }
        return new(sum);
    }

    public static Polynomial operator *(Polynomial x, Polynomial y)
    {
        var product = new Dictionary<Monomial, Fraction>();
        foreach (var (own, factor) in x.Terms)
        {
            foreach (var (other, otherFactor) in y.Terms)
            {
                AddTo(product, own * other, factor * otherFactor);
            }
        }
        return new(product);
    }

    public Polynomial Times(Fraction factor) => new(factor.IsZero ? [] : terms.ToDictionary(static term => term.Key, term => term.Value * factor));

    public Polynomial Power(int exponent)
    {
        var power = Of(Fraction.One);
        for (var i = 0; i < exponent; i++)
        {
            power *= this;
            if (power.Terms.Count > MaxTerms)
            {
                throw PrologErrors.ResourceError("memory");
            }
        }
        return power;
    }

    // Null when variables are multiplied in it.
    public LinearForm? ToLinear()
    {
        if (this.Degree > 1)
        {
            return null;
        }
        var sum = terms.Where(static term => term.Key.Degree == 1).Select(static term => (term.Key.Columns[0], term.Value)).OrderBy(static term => term.Item1);
        return new([.. sum], terms.GetValueOrDefault(new([])));
    }

    // With a form in the place of every variable.
    public Polynomial Substitute(Func<int, LinearForm> formOf)
    {
        var sum = new Dictionary<Monomial, Fraction>();
        foreach (var (monomial, factor) in terms)
        {
            var product = Of(factor);
            foreach (var column in monomial.Columns)
            {
                product *= Of(formOf(column));
            }
            foreach (var (own, ownFactor) in product.Terms)
            {
                AddTo(sum, own, ownFactor);
            }
        }
        return new(sum);
    }

    private static void AddTo(Dictionary<Monomial, Fraction> sum, Monomial monomial, Fraction factor)
    {
        factor += sum.GetValueOrDefault(monomial);
        if (factor.IsZero)
        {
            sum.Remove(monomial);
        }
        else
        {
            sum[monomial] = factor;
        }
    }
}
