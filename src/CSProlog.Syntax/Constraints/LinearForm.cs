namespace CSProlog;

/// <summary>
/// A sum of variables, each some number of times, and a number. A variable is told by the number of its column, and the columns go up.
/// </summary>
internal sealed class LinearForm((int Column, Fraction Factor)[] terms, Fraction constant)
{
    public (int Column, Fraction Factor)[] Terms => terms;

    public Fraction Constant => constant;

    public bool IsConstant => terms.Length == 0;

    public static LinearForm Of(Fraction constant) => new([], constant);

    public static LinearForm OfColumn(int column) => new([(column, Fraction.One)], Fraction.Zero);

    // x + factor * y.
    public static LinearForm Add(LinearForm x, LinearForm y, Fraction factor)
    {
        if (factor.IsZero)
        {
            return x;
        }
        var sum = new List<(int, Fraction)>(x.Terms.Length + y.Terms.Length);
        var (i, j) = (0, 0);
        while (i < x.Terms.Length || j < y.Terms.Length)
        {
            if (j == y.Terms.Length || (i < x.Terms.Length && x.Terms[i].Column < y.Terms[j].Column))
            {
                sum.Add(x.Terms[i++]);
            }
            else if (i == x.Terms.Length || y.Terms[j].Column < x.Terms[i].Column)
            {
                sum.Add((y.Terms[j].Column, factor * y.Terms[j].Factor));
                j++;
            }
            else
            {
                var both = x.Terms[i].Factor + (factor * y.Terms[j].Factor);
                if (!both.IsZero)
                {
                    sum.Add((x.Terms[i].Column, both));
                }
                i++;
                j++;
            }
        }
        return new([.. sum], x.Constant + (factor * y.Constant));
    }

    public LinearForm Plus(Fraction number) => new(terms, constant + number);

    public LinearForm Times(Fraction factor) => factor.IsZero ? Of(Fraction.Zero) : factor.IsOne ? this : new(Array.ConvertAll(terms, term => (term.Column, term.Factor * factor)), constant * factor);

    public Fraction FactorOf(int column)
    {
        var (low, high) = (0, terms.Length - 1);
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (terms[middle].Column == column)
            {
                return terms[middle].Factor;
            }
            (low, high) = terms[middle].Column < column ? (middle + 1, high) : (low, middle - 1);
        }
        return Fraction.Zero;
    }

    // With a form in the place of a variable.
    public LinearForm Substitute(int column, LinearForm form)
    {
        var factor = this.FactorOf(column);
        return factor.IsZero ? this : Add(new(Array.FindAll(terms, term => term.Column != column), constant), form, factor);
    }

    // The variable that this being zero says most about, solved for: the newest one that needs no division, or else the newest one.
    public (int Column, LinearForm Form) Solve(Predicate<int>? isWanted = null)
    {
        var at = -1;
        for (var i = 0; i < terms.Length; i++)
        {
            if ((isWanted is null || isWanted(terms[i].Column)) && (at < 0 || Fraction.Abs(terms[i].Factor).IsOne || !Fraction.Abs(terms[at].Factor).IsOne))
            {
                at = i;
            }
        }
        var (column, factor) = terms[at];
        return (column, new LinearForm([.. terms[..at], .. terms[(at + 1)..]], constant).Times(-Fraction.One / factor));
    }

    public Fraction ValueAt(IReadOnlyList<Fraction> point)
    {
        var value = constant;
        foreach (var (column, factor) in terms)
        {
            value += factor * point[column];
        }
        return value;
    }

    // The same with other numbers for the columns.
    public LinearForm Renumber(int[] columns)
    {
        var renumbered = Array.ConvertAll(terms, term => (columns[term.Column], term.Factor));
        Array.Sort(renumbered, static (x, y) => x.Item1.CompareTo(y.Item1));
        return new(renumbered, constant);
    }
}
