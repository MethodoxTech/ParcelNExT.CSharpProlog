namespace CSProlog;

/// <summary>
/// One step of work for the machine, linked to the steps that follow it.
/// </summary>
internal abstract class Goal(Goal? next)
{
    public Goal? Next { get; } = next;
}

/// <summary>
/// A term to call.
/// </summary>
internal sealed class CallGoal(Term term, int cutBarrier, Goal? next, int depth = 1) : Goal(next)
{
    public Term Term { get; } = term;

    // The depth of the call, which tracing reports. A goal of the query has the depth 1.
    public int Depth { get; } = depth;

    // A cut in this goal removes the choice points above this height.
    public int CutBarrier { get; } = cutBarrier;
}

/// <summary>
/// Removes the choice points above a height, such as after the condition of if-then-else.
/// </summary>
internal sealed class CutGoal(int height, Goal? next) : Goal(next)
{
    public int Height { get; } = height;
}

/// <summary>
/// Comes after the condition of a soft cut, <c>(Condition *-> Then ; Else)</c>, and takes the else branch away.
/// </summary>
internal sealed class SoftCutGoal(AlternativeChoicePoint @else, Goal? next) : Goal(next)
{
    public AlternativeChoicePoint Else { get; } = @else;
}

/// <summary>
/// Marks the end of the goal of a negation, which fails when it gets here.
/// </summary>
internal sealed class NegationExitGoal(NegationChoicePoint choicePoint, int height, Goal? next) : Goal(next)
{
    public NegationChoicePoint ChoicePoint { get; } = choicePoint;

    // The number of choice points below the one of the negation.
    public int Height { get; } = height;
}

/// <summary>
/// Puts an answer of a tabled predicate into its table, then fails to get the next one.
/// </summary>
// Its next goals are never run. They are kept so that an exception still finds the catch/3 around the call.
internal sealed class TableAnswerGoal(Table table, Var[] variables, int uncertainty, Goal? next) : Goal(next)
{
    public Table Table { get; } = table;

    // The variables of the call. Their values are the answer.
    public Var[] Variables { get; } = variables;

    public int Uncertainty { get; } = uncertainty;
}

/// <summary>
/// Comes after the predicates that make one value of the one that a table keeps and a new one.
/// </summary>
internal sealed class TableMergeGoal(Table table, Term key, TableAnswer answer, Term[] values, Goal? next) : Goal(next)
{
    public Table Table { get; } = table;

    public Term Key { get; } = key;

    public TableAnswer Answer { get; } = answer;

    public Term[] Values { get; } = values;
}

/// <summary>
/// Marks the end of the goal of a <c>setup_call_cleanup/3</c>. When the goal left no choice, it is done, and its cleanup runs.
/// </summary>
internal sealed class CleanupExitGoal(CleanupChoicePoint choicePoint, Goal? next) : Goal(next)
{
    public CleanupChoicePoint ChoicePoint { get; } = choicePoint;
}

/// <summary>
/// Marks the end of the goal of a <c>catch/3</c>. While this marker is in the goals that follow, the catch is active.
/// </summary>
internal sealed class CatchExitGoal(CatchChoicePoint choicePoint, Goal? next) : Goal(next)
{
    public CatchChoicePoint ChoicePoint { get; } = choicePoint;
}

/// <summary>
/// Adds a copy of the template of a running <c>findall/3</c> to its results, then fails to get the next solution.
/// </summary>
// Its next goals are never run. They are kept so that an exception inside findall/3 still finds the catch/3 around it.
internal sealed class FindallCollectGoal(FindallChoicePoint choicePoint, Goal? next) : Goal(next)
{
    public FindallChoicePoint ChoicePoint { get; } = choicePoint;
}

/// <summary>
/// Reports the Exit port of a traced call, which has just succeeded.
/// </summary>
internal sealed class TraceExitGoal(TraceBox box, Goal? next) : Goal(next)
{
    public TraceBox Box { get; } = box;
}

/// <summary>
/// One traced call of a predicate, a "box" of the procedure box model.
/// </summary>
internal sealed class TraceBox(Term goal, PredicateIndicator indicator, int depth)
{
    public Term Goal { get; } = goal;

    public PredicateIndicator Indicator { get; } = indicator;

    public int Depth { get; } = depth;
}
