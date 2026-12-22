namespace CSProlog;

/// <summary>
/// Looks for the least value of a form when some others have to be whole numbers: it leaves that out first, and where a number that should be whole is not,
/// it tries what lies below and what lies above (Land and Doig, 1960).
/// </summary>
internal sealed class WholeSearch
{
    private readonly LinearStore store;
    private readonly LinearForm[] whole;
    private readonly CancellationToken cancellationToken;
    private Fraction? least;
    private Fraction[] values = [];

    public WholeSearch(LinearStore store, LinearForm[] whole, CancellationToken cancellationToken)
    {
        (this.whole, this.cancellationToken) = (whole, cancellationToken);
        this.store = new LinearStore(store, cancellationToken);
    }

    // Null when there is none, or no limit to it.
    public (Fraction Value, Fraction[] Whole)? Minimize(LinearForm goal)
    {
        if (this.TryTighten())
        {
            this.Search(this.store, goal);
        }
        return this.least is { } value ? (value, this.values) : null;
    }

    // An inequality between whole numbers alone leaves a gap to the next one that it can reach. Above 1 begins at 2.
    private bool TryTighten()
    {
        var columns = this.whole.Where(static form => form is { Constant.IsInteger: true, Terms: [var (_, factor)] } && Fraction.Abs(factor).IsOne).Select(static form => form.Terms[0].Column).ToHashSet();
        foreach (var (form, isStrict) in this.store.Bounds.ToArray())
        {
            if (Array.TrueForAll(form.Terms, term => columns.Contains(term.Column)))
            {
                var scale = LinearWriter.WithoutFractions(form.Terms.Select(static term => term.Factor));
                var own = form.Times(scale);

                // terms + constant =< 0, so the terms are at most the largest whole number up to there.
                var most = (-own.Constant).Floor();
                if (isStrict && most == -own.Constant)
                {
                    most -= 1;
                }
                if (!this.store.AddBound(own.Plus(-own.Constant - most), isStrict: false))
                {
                    return false;
                }
            }
        }
        return true;
    }

    private void Search(LinearStore from, LinearForm goal)
    {
        this.cancellationToken.ThrowIfCancellationRequested();
        var (highest, point) = from.Maximize(goal.Times(-1));
        if (highest is not { } value || (this.least is { } known && -value >= known))
        {
            return;
        }
        var now = Array.ConvertAll(this.whole, form => from.Reduce(form).ValueAt(point));
        var at = Array.FindIndex(now, static number => !number.IsInteger);
        if (at < 0)
        {
            // These numbers will do, unless they are just where a strict inequality no longer holds.
            var there = new LinearStore(from, this.cancellationToken);
            if (this.whole.Index().All(form => there.AddEquation(form.Item.Plus(-now[form.Index]))))
            {
                (this.least, this.values) = (-value, now);
                return;
            }
            at = Array.FindIndex(this.whole, form => !from.Reduce(form).IsConstant);
            this.Try(from, goal, this.whole[at].Plus(-now[at]), LinearRelation.Equal);
            this.Try(from, goal, this.whole[at].Plus(1 - now[at]), LinearRelation.AtMost);
            this.Try(from, goal, this.whole[at].Times(-1).Plus(now[at] + 1), LinearRelation.AtMost);
            return;
        }
        var low = now[at].Floor();
        this.Try(from, goal, this.whole[at].Plus(-low), LinearRelation.AtMost);
        this.Try(from, goal, this.whole[at].Times(-1).Plus(low + 1), LinearRelation.AtMost);
    }

    private void Try(LinearStore from, LinearForm goal, LinearForm form, LinearRelation relation)
    {
        var next = new LinearStore(from, this.cancellationToken);
        if (relation is LinearRelation.Equal ? next.AddEquation(form) : next.AddBound(form, isStrict: false))
        {
            this.Search(next, goal);
        }
    }
}
