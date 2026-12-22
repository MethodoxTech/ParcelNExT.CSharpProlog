namespace CSProlog;

/// <summary>
/// The simplex method of George Dantzig over exact fractions: how large a form can become while others stay at or below zero.
/// </summary>
/// <remarks>
/// It begins at a point where all of them do, which a <see cref="LinearStore"/> always has, so there is no first phase to find one. The variables themselves have
/// no bounds. Each of them moves once at most from being zero to being worked out, and never back.
/// </remarks>
internal sealed class LinearProgram
{
    private readonly IReadOnlyList<Fraction> start;
    private readonly int[] columns;
    private readonly CancellationToken cancellationToken;

    // What is worked out in each row, and what stands at zero in each column. A number below the count of rows is the slack of a form, and one from there on is a variable.
    private readonly int[] rowNames;
    private readonly int[] columnNames;
    private readonly Fraction[][] table;
    private readonly Fraction[] slack;
    private readonly Fraction[] gain;
    private Fraction value;

    private LinearProgram(LinearForm goal, List<LinearForm> forms, int[] columns, IReadOnlyList<Fraction> start, CancellationToken cancellationToken)
    {
        (this.start, this.columns, this.cancellationToken) = (start, columns, cancellationToken);
        this.rowNames = [.. Enumerable.Range(0, forms.Count)];
        this.columnNames = [.. Enumerable.Range(forms.Count, columns.Length)];
        this.slack = [.. forms.Select(form => -form.ValueAt(start))];
        this.table = [.. forms.Select(form => Array.ConvertAll(columns, column => -form.FactorOf(column)))];
        this.gain = Array.ConvertAll(columns, goal.FactorOf);
        this.value = goal.ValueAt(start);
    }

    // The largest value of a form, or null when there is none, and a point where it has that value. With "enough" any point will do where the value is above it.
    public static (Fraction? Value, Fraction[] Point) Maximize(LinearForm goal, IReadOnlyList<LinearForm> forms, IReadOnlyList<Fraction> start, Fraction? enough, CancellationToken cancellationToken)
    {
        // Only what has to do with the goal counts.
        var columns = goal.Terms.Select(static term => term.Column).ToHashSet();
        var near = new List<LinearForm>();
        var rest = forms.ToList();
        for (var count = -1; count != near.Count;)
        {
            count = near.Count;
            rest.RemoveAll(form =>
            {
                var isNear = Array.Exists(form.Terms, term => columns.Contains(term.Column));
                if (isNear)
                {
                    near.Add(form);
                    columns.UnionWith(form.Terms.Select(static term => term.Column));
                }
                return isNear;
            });
        }
        int[] ordered = [.. columns];
        Array.Sort(ordered);
        return new LinearProgram(goal, near, ordered, start, cancellationToken).Run(enough);
    }

    private (Fraction? Value, Fraction[] Point) Run(Fraction? enough)
    {
        // The largest gain is the quickest way up. While a step leads nowhere, the first gain is what makes sure to come out of there (Bland, 1977).
        var isStuck = false;
        while (enough is null || this.value <= enough)
        {
            this.cancellationToken.ThrowIfCancellationRequested();
            if (this.Enter(isStuck) is not (>= 0 and var column))
            {
                return (this.value, this.Point());
            }
            var isUp = this.gain[column].Sign > 0;
            var row = -1;
            var least = Fraction.Zero;
            for (var i = 0; i < this.table.Length; i++)
            {
                var factor = this.table[i][column];
                if (this.rowNames[i] < this.table.Length && factor.Sign == (isUp ? -1 : 1))
                {
                    var limit = this.slack[i] / Fraction.Abs(factor);
                    if (row < 0 || limit < least || (limit == least && this.rowNames[i] < this.rowNames[row]))
                    {
                        (row, least) = (i, limit);
                    }
                }
            }
            if (row < 0)
            {
                // Nothing stops it. As far as it takes, then, or for ever.
                if (enough is null)
                {
                    return (null, this.Point());
                }
                var step = ((enough.Value - this.value) / Fraction.Abs(this.gain[column])) + 1;
                return (this.value + (step * Fraction.Abs(this.gain[column])), this.Point(column, isUp ? step : -step));
            }
            isStuck = least.IsZero;
            this.Pivot(row, column);
        }
        return (this.value, this.Point());
    }

    // What to move away from zero, or -1 when nothing would be gained. A slack can only grow.
    private int Enter(bool isFirst)
    {
        var best = -1;
        for (var j = 0; j < this.gain.Length; j++)
        {
            var isSlack = this.columnNames[j] < this.table.Length;
            if (this.gain[j].Sign > 0 || (!isSlack && this.gain[j].Sign < 0))
            {
                if (!isSlack)
                {
                    return j;
                }
                if (best < 0 || (isFirst ? this.columnNames[j] < this.columnNames[best] : this.gain[j] > this.gain[best]))
                {
                    best = j;
                }
            }
        }
        return best;
    }

    private void Pivot(int row, int column)
    {
        var own = this.table[row];
        var by = -Fraction.One / own[column];
        for (var j = 0; j < own.Length; j++)
        {
            own[j] = j == column ? -by : own[j] * by;
        }
        this.slack[row] *= by;
        for (var i = 0; i < this.table.Length; i++)
        {
            if (i != row && !this.table[i][column].IsZero)
            {
                this.slack[i] += this.table[i][column] * this.slack[row];
                Replace(this.table[i], own, column);
            }
        }
        this.value += this.gain[column] * this.slack[row];
        Replace(this.gain, own, column);
        (this.rowNames[row], this.columnNames[column]) = (this.columnNames[column], this.rowNames[row]);
    }

    private static void Replace(Fraction[] row, Fraction[] own, int column)
    {
        var factor = row[column];
        for (var j = 0; j < row.Length; j++)
        {
            row[j] = j == column ? factor * own[j] : own[j].IsZero ? row[j] : row[j] + (factor * own[j]);
        }
    }

    private Fraction[] Point(int column = -1, Fraction step = default)
    {
        Fraction[] point = [.. this.start];
        for (var i = 0; i < this.table.Length; i++)
        {
            if (this.rowNames[i] >= this.table.Length)
            {
                point[this.columns[this.rowNames[i] - this.table.Length]] += this.slack[i] + (column < 0 ? Fraction.Zero : this.table[i][column] * step);
            }
        }
        if (column >= 0 && this.columnNames[column] >= this.table.Length)
        {
            point[this.columns[this.columnNames[column] - this.table.Length]] += step;
        }
        return point;
    }
}
