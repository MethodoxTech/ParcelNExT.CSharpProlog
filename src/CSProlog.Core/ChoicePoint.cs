namespace CSProlog;

/// <summary>
/// A point that backtracking can go back to.
/// </summary>
internal abstract class ChoicePoint(int mark, Goal? continuation)
{
    public int Mark { get; } = mark;

    public Goal? Continuation { get; } = continuation;

    // The newest variable when this became the newest choice point. Going back here makes every later one garbage.
    public long LastSerial { get; set; }
}

/// <summary>
/// The choice points of a query, the newest on top. It tells the bindings how old the newest one is, and has them drop the trail entries that only the ones
/// taken away needed.
/// </summary>
internal sealed class ChoicePointStack(Bindings bindings)
{
    private readonly List<ChoicePoint> items = [];

    public int Count => this.items.Count;

    public ChoicePoint Top => this.items[^1];

    public ChoicePoint this[int index] => this.items[index];

    public void Push(ChoicePoint item)
    {
        this.items.Add(item);
        this.Renew(item);
    }

    // For the choice point on top, when variables made since it was pushed can be bound and have to be free again when it is gone back to.
    public void Renew(ChoicePoint top)
    {
        top.LastSerial = bindings.LastSerial;
        bindings.Protect(top.LastSerial);
    }

    public void Pop() => this.CutTo(this.items.Count - 1);

    // Takes away all above this height.
    public void CutTo(int height)
    {
        if (height >= this.items.Count)
        {
            return;
        }
        var mark = this.items[height].Mark;
        this.items.RemoveRange(height, this.items.Count - height);
        bindings.Protect(height > 0 ? this.items[height - 1].LastSerial : null);
        bindings.Tidy(mark);
    }

    public int LastIndexOf(ChoicePoint item) => this.items.LastIndexOf(item);

    public bool Exists(Predicate<ChoicePoint> match) => this.items.Exists(match);
}

/// <summary>
/// The remaining clauses of a call to a user predicate.
/// </summary>
internal sealed class ClauseChoicePoint(int mark, Goal? continuation, Term goal, ClauseRange clauses, int cutBarrier, int depth, TraceBox? box)
    : ChoicePoint(mark, continuation)
{
    public int Depth { get; } = depth;

    public TraceBox? Box { get; } = box;

    public Term Goal { get; } = goal;

    public ClauseRange Clauses { get; } = clauses;

    public int CutBarrier { get; } = cutBarrier;

    // The clause to try next, or null when there is no more. The clauses before it have been tried, or cannot match.
    public Clause? NextClause { get; set; }

    // The place after it.
    public int NextIndex = clauses.Start;

    // The first argument of the goal, when it is known. A clause whose first argument is something else is passed over,
    // so that the last clause that can match leaves no choice behind.
    public Term? FirstArgument { get; init; }
}

/// <summary>
/// The running iterator of a nondeterministic builtin predicate.
/// </summary>
internal sealed class IteratorChoicePoint(int mark, Goal? continuation, IEnumerator<bool> iterator, PredicateIndicator indicator, TraceBox? box)
    : ChoicePoint(mark, continuation)
{
    public PredicateIndicator Indicator { get; } = indicator;

    public TraceBox? Box { get; } = box;

    public IEnumerator<bool> Iterator { get; } = iterator;
}

/// <summary>
/// One more way to go on, such as the right branch of a disjunction. Backtracking runs its continuation once.
/// </summary>
internal sealed class AlternativeChoicePoint(int mark, Goal? continuation) : ChoicePoint(mark, continuation)
{
    // Set by a soft cut. It takes this way out without the choices made after it, which a cut would remove too.
    public bool IsCut { get; set; }
}

/// <summary>
/// A running <c>setup_call_cleanup/3</c>. Whatever takes it away runs its cleanup: the goal has no more answers, a cut, an exception, or the end of the query.
/// </summary>
internal sealed class CleanupChoicePoint(int mark, Goal? continuation, Term cleanup, int depth) : ChoicePoint(mark, continuation)
{
    public Term Cleanup { get; } = cleanup;

    public int Depth { get; } = depth;
}

/// <summary>
/// A running <c>catch/3</c>. Backtracking into it just fails.
/// </summary>
internal sealed class CatchChoicePoint(int mark, Goal? continuation, Term catcher, Term recovery, int depth)
    : ChoicePoint(mark, continuation)
{
    // The depth of the catch/3 call, which the recovery goal also has.
    public int Depth { get; } = depth;

    public Term Catcher { get; } = catcher;

    public Term Recovery { get; } = recovery;
}

/// <summary>
/// A running <c>findall/3</c>. When backtracking reaches it, all solutions are found, and the results are unified with the bag.
/// </summary>
internal sealed class FindallChoicePoint(int mark, Goal? continuation, Term template, Term bag)
    : ChoicePoint(mark, continuation)
{
    public Term Template { get; } = template;

    public Term Bag { get; } = bag;

    public List<Term> Results { get; } = [];
}

/// <summary>
/// Reports the Fail port of a traced call when backtracking reaches it, then lets backtracking go on.
/// </summary>
internal sealed class TraceFailChoicePoint(int mark, TraceBox box) : ChoicePoint(mark, null)
{
    public TraceBox Box { get; } = box;
}
