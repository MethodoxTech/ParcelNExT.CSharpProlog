using System.Numerics;

namespace CSProlog;

/// <summary>
/// What some linear constraints come to, over fractions: equations, which are solved, and inequalities between the variables that these leave open.
/// </summary>
/// <remarks>
/// <para>It is kept in a form that answers most questions by itself. Every variable is a form over the open ones, and no inequality is an equation in disguise,
/// as <c>X >= 3</c> and <c>X =&lt; 3</c> are together: where two or more come to that, the equation is found and solved. So a variable that can have one value
/// only has it, and a strict inequality or a "not equal" can be broken only where it says that a number is not itself.</para>
/// <para>The means is a point in the middle, for which every inequality holds with something to spare. What is added and holds there needs no work. Otherwise a
/// <see cref="LinearProgram"/> goes from there to where it would hold, if it gets there, and the middle moves between the two.</para>
/// </remarks>
internal sealed class LinearStore
{
    // How far apart two numbers may be over the reals and still be the same, since values there are rounded on their way through a program.
    private static readonly Fraction near = Fraction.One / 1_000_000_000;

    // From how many bits on the denominators of the point are worth rounding.
    private const int LongDenominator = 32;

    private readonly CancellationToken cancellationToken;
    private readonly List<LinearForm> forms;
    private readonly List<(LinearForm Form, bool IsStrict)> bounds;
    private readonly List<LinearForm> different;
    private List<Fraction> point;

    public LinearStore(bool isReal, CancellationToken cancellationToken) => (this.IsReal, this.cancellationToken, this.forms, this.bounds, this.different, this.point) = (isReal, cancellationToken, [], [], [], []);

    public LinearStore(LinearStore other, CancellationToken cancellationToken)
        => (this.IsReal, this.cancellationToken, this.forms, this.bounds, this.different, this.point, this.Changes) = (other.IsReal, cancellationToken, [.. other.forms], [.. other.bounds], [.. other.different], [.. other.point], other.Changes);

    // Whether numbers are the rounded ones of a computer, to which a little more or less makes no difference.
    public bool IsReal { get; }

    // Goes up whenever there is something new to know.
    public int Changes { get; private set; }

    // What every variable is. An open one is itself.
    public IReadOnlyList<LinearForm> Forms => this.forms;

    // Forms that are at most zero, or below zero where that is strict.
    public IReadOnlyList<(LinearForm Form, bool IsStrict)> Bounds => this.bounds;

    // Forms that are not zero.
    public IReadOnlyList<LinearForm> Different => this.different;

    public bool IsOpen(int column) => this.forms[column] is { Constant.IsZero: true, Terms: [var (own, factor)] } && own == column && factor.IsOne;

    public int AddColumn()
    {
        this.forms.Add(LinearForm.OfColumn(this.forms.Count));
        this.point.Add(Fraction.Zero);
        return this.forms.Count - 1;
    }

    // Takes in another store, whose columns come after those that are here.
    public void Append(LinearStore other)
    {
        var columns = Enumerable.Range(this.forms.Count, other.forms.Count).ToArray();
        this.forms.AddRange(other.forms.Select(form => form.Renumber(columns)));
        this.bounds.AddRange(other.bounds.Select(bound => (bound.Form.Renumber(columns), bound.IsStrict)));
        this.different.AddRange(other.different.Select(form => form.Renumber(columns)));
        this.point.AddRange(other.point);
        this.Changes++;
    }

    // Only some of the columns, with new numbers. The others must not be in any form.
    public LinearStore Keep(int[] kept)
    {
        var columns = new int[this.forms.Count];
        for (var i = 0; i < kept.Length; i++)
        {
            columns[kept[i]] = i;
        }
        var store = new LinearStore(this.IsReal, this.cancellationToken) { point = [.. kept.Select(column => this.point[column])], Changes = this.Changes };
        store.forms.AddRange(kept.Select(column => this.forms[column].Renumber(columns)));
        store.bounds.AddRange(this.bounds.Select(bound => (bound.Form.Renumber(columns), bound.IsStrict)));
        store.different.AddRange(this.different.Select(form => form.Renumber(columns)));
        return store;
    }

    // The same variables, all of them open, with some inequalities that hold where those here do.
    public LinearStore With(IEnumerable<(LinearForm Form, bool IsStrict)> others)
    {
        var store = new LinearStore(this.IsReal, this.cancellationToken) { point = [.. this.forms.Select(form => form.ValueAt(this.point))] };
        store.forms.AddRange(Enumerable.Range(0, this.forms.Count).Select(LinearForm.OfColumn));
        store.bounds.AddRange(others);
        return store;
    }

    // The form over the open variables.
    public LinearForm Reduce(LinearForm form)
    {
        var reduced = LinearForm.Of(form.Constant);
        foreach (var (column, factor) in form.Terms)
        {
            reduced = LinearForm.Add(reduced, this.forms[column], factor);
        }
        return reduced;
    }

    public bool IsZero(Fraction number) => number.IsZero || (this.IsReal && Fraction.Abs(number) <= near);

    // Says that a form is zero. False when it cannot be, and then the store is of no more use, as with the other two.
    public bool AddEquation(LinearForm form)
    {
        form = this.Reduce(form);
        if (form.IsConstant)
        {
            return this.IsZero(form.Constant);
        }
        var here = form.ValueAt(this.point);
        if (here.IsZero)
        {
            return this.Solve(form);
        }
        if (here.Sign < 0)
        {
            (form, here) = (form.Times(-1), -here);
        }

        // From where it is above zero to where it is below, the point in between is still in the middle.
        var (there, end) = this.Climb(form.Times(-1), Fraction.Zero);
        if (there!.Value.Sign > 0)
        {
            this.Move(end, here / (here + there.Value));
            return this.Solve(form);
        }
        return this.TryTouch(ref form, there.Value) && this.SolveOnFace(form, end);
    }

    // Says that a form is at most zero, or below it.
    public bool AddBound(LinearForm form, bool isStrict)
    {
        form = this.Reduce(form);
        if (form.IsConstant)
        {
            return form.Constant.Sign < 0 || (!isStrict && this.IsZero(form.Constant));
        }
        var here = form.ValueAt(this.point);
        if (here.Sign >= 0)
        {
            var (there, end) = this.Climb(form.Times(-1), Fraction.Zero);
            if (there!.Value.Sign <= 0)
            {
                return !isStrict && this.TryTouch(ref form, there.Value) && this.SolveOnFace(form, end);
            }
            this.Move(end, Between(here / (here + there.Value)));
        }
        this.Insert(form, isStrict);
        this.Changes++;
        this.RoundPoint();
        for (var i = this.different.Count - 1; i >= 0; i--)
        {
            // It may be the end of the inequality that is ruled out.
            var difference = this.different[i];
            this.different.RemoveAt(i);
            this.AddDifference(difference);
        }
        return true;
    }

    // Says that a form is not zero.
    public bool AddDifference(LinearForm form)
    {
        form = this.Reduce(form);
        if (form.IsConstant)
        {
            return !this.IsZero(form.Constant);
        }
        form = form.Times(Fraction.One / form.Terms[0].Factor);
        for (var i = 0; i < this.bounds.Count; i++)
        {
            // At most a number, and not that number.
            var (bound, isStrict) = this.bounds[i];
            if (IsSame(bound.Terms[0].Factor.Sign < 0 ? form.Times(-1) : form, bound) && Fraction.Abs(bound.Constant) == Fraction.Abs(form.Constant) && bound.Constant.Sign == bound.Terms[0].Factor.Sign * form.Constant.Sign)
            {
                this.bounds[i] = (bound, true);
                return true;
            }
        }
        if (!this.different.Exists(other => IsSame(form, other) && other.Constant == form.Constant))
        {
            this.different.Add(form);
        }
        return true;
    }

    // The largest value of a form, or null when it has none, and a point that has it, of which only the open variables count.
    public (Fraction? Value, Fraction[] Point) Maximize(LinearForm form) => this.Climb(this.Reduce(form), null);

    // The least upper bound may be reached only where a strict inequality does not hold.
    public bool IsReached(LinearForm form, Fraction value) => new LinearStore(this, this.cancellationToken).AddEquation(form.Plus(-value));

    public Fraction ValueAt(int column, IReadOnlyList<Fraction> at) => this.forms[column].ValueAt(at);

    private (Fraction? Value, Fraction[] Point) Climb(LinearForm goal, Fraction? enough, IReadOnlyList<Fraction>? from = null)
        => LinearProgram.Maximize(goal, [.. this.bounds.Select(static bound => bound.Form)], from ?? this.point, enough, this.cancellationToken);

    // Over the reals, inequalities that miss one another by next to nothing meet.
    private bool TryTouch(ref LinearForm form, Fraction miss)
    {
        form = form.Plus(miss);
        return this.IsZero(miss);
    }

    // Goes some part of the way to a point that need not have anything to spare.
    private void Move(Fraction[] end, Fraction part)
    {
        for (var i = 0; i < end.Length; i++)
        {
            if (this.point[i] != end[i])
            {
                this.point[i] += part * (end[i] - this.point[i]);
            }
        }
    }

    // Every move makes the numbers of the point longer, while any point in the middle will do.
    private void RoundPoint()
    {
        if (this.point.TrueForAll(static value => value.Denominator.GetBitLength() <= LongDenominator))
        {
            return;
        }
        foreach (var bits in (ReadOnlySpan<int>)[4, 12, LongDenominator - 1])
        {
            var parts = BigInteger.One << bits;
            List<Fraction> rounded = [.. this.point.Select(value => Fraction.Of((value * parts).Floor(), parts))];
            if (this.bounds.TrueForAll(bound => bound.Form.ValueAt(rounded).Sign < 0))
            {
                this.point = rounded;
                return;
            }
        }
    }

    // A simple fraction above a given one and below 1.
    private static Fraction Between(Fraction low)
    {
        var parts = (Fraction.One / (1 - low)).Floor() + 1;
        return Fraction.Of(parts - 1, parts);
    }

    // An equation that only the edge of what the inequalities allow has. Some of them hold on all of that edge with nothing to spare, and are equations now.
    private bool SolveOnFace(LinearForm form, Fraction[] end)
    {
        this.point = [.. end];
        if (!this.Solve(form))
        {
            return false;
        }
        while (true)
        {
            var tight = this.bounds.FindAll(bound => bound.Form.ValueAt(this.point).IsZero);
            if (tight.Count == 0)
            {
                return true;
            }

            // All that they could have to spare together. Half way there each has some that has it at either end.
            var (there, other) = this.Climb(tight.Aggregate(LinearForm.Of(Fraction.Zero), static (sum, bound) => LinearForm.Add(sum, bound.Form, -1)), Fraction.Zero);
            if (there!.Value.Sign > 0)
            {
                this.Move(other, Fraction.One / 2);
                continue;
            }
            return !tight.Exists(static bound => bound.IsStrict) && tight.TrueForAll(bound => this.Solve(this.Reduce(bound.Form)));
        }
    }

    // Puts what a variable is in the place of it everywhere. The point has to be one where the form is zero.
    private bool Solve(LinearForm form)
    {
        if (form.IsConstant)
        {
            return this.IsZero(form.Constant);
        }
        this.Changes++;
        var (column, own) = form.Solve();
        for (var i = 0; i < this.forms.Count; i++)
        {
            this.forms[i] = this.forms[i].Substitute(column, own);
        }
        var changed = new List<(LinearForm Form, bool IsStrict)>();
        for (var i = this.bounds.Count - 1; i >= 0; i--)
        {
            if (!this.bounds[i].Form.FactorOf(column).IsZero)
            {
                changed.Add((this.bounds[i].Form.Substitute(column, own), this.bounds[i].IsStrict));
                this.bounds.RemoveAt(i);
            }
        }
        foreach (var (bound, isStrict) in changed)
        {
            if (!bound.IsConstant)
            {
                this.Insert(bound, isStrict);
            }
            else if (bound.Constant.Sign > 0 || (isStrict && bound.Constant.IsZero))
            {
                return false;
            }
        }
        for (var i = this.different.Count - 1; i >= 0; i--)
        {
            if (!this.different[i].FactorOf(column).IsZero)
            {
                var difference = this.different[i].Substitute(column, own);
                this.different.RemoveAt(i);
                if (!this.AddDifference(difference))
                {
                    return false;
                }
            }
        }
        return true;
    }

    // Of two inequalities that differ only in the number, one is enough.
    private void Insert(LinearForm form, bool isStrict)
    {
        form = form.Times(Fraction.One / Fraction.Abs(form.Terms[0].Factor));
        for (var i = 0; i < this.bounds.Count; i++)
        {
            var (other, isOtherStrict) = this.bounds[i];
            if (IsSame(form, other))
            {
                if (form.Constant > other.Constant || (form.Constant == other.Constant && isStrict))
                {
                    this.bounds[i] = (form, isStrict || (form.Constant == other.Constant && isOtherStrict));
                }
                return;
            }
        }
        this.bounds.Add((form, isStrict));
    }

    private static bool IsSame(LinearForm x, LinearForm y) => x.Terms.AsSpan().SequenceEqual(y.Terms);
}
