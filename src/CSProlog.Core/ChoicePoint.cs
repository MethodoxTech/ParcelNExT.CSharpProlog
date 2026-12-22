using System.Collections.Immutable;

namespace CSProlog;

/// <summary>
/// A point that backtracking can go back to.
/// </summary>
internal abstract class ChoicePoint(int mark, Goal? continuation)
{
    public int Mark { get; } = mark;

    public Goal? Continuation { get; } = continuation;
}

/// <summary>
/// The remaining clauses of a call to a user predicate.
/// </summary>
internal sealed class ClauseChoicePoint(int mark, Goal? continuation, Term goal, ImmutableList<Clause> clauses, int cutBarrier, int depth, TraceBox? box)
    : ChoicePoint(mark, continuation)
{
    public int Depth { get; } = depth;

    public TraceBox? Box { get; } = box;

    public Term Goal { get; } = goal;

    public ImmutableList<Clause> Clauses { get; } = clauses;

    public int CutBarrier { get; } = cutBarrier;

    // The clause to try next. The clauses before it have been tried, or cannot match.
    public int NextIndex { get; set; }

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
