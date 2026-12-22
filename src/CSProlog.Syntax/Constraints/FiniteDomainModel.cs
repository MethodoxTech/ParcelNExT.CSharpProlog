using System.Numerics;

namespace CSProlog;

/// <summary>
/// Searches for the answers of a problem over whole numbers beside the engine, which takes turns with it on a search that turns out to be a hard one.
/// </summary>
/// <param name="model">What is to be found, and the rules between.</param>
/// <param name="cancellationToken">Stops the search.</param>
/// <returns>
/// The answers one after another, each a value for every variable of the model, or <see langword="null"/> when the model has something in it that the search has no way to say.
/// Those that differ only in variables that are not in <see cref="FiniteDomainModel.Choices"/> count as one, of which any is given.
/// A <see langword="null"/> among them says that there is no further answer yet but there may be one, so that the engine goes on with its own search for a while before it asks again.
/// It is best to let the work done say when, not the clock, because then the same question always has its answers in the same order.
/// </returns>
public delegate IEnumerable<long[]?>? FiniteDomainSearch(FiniteDomainModel model, CancellationToken cancellationToken);

/// <summary>
/// How a sum compares with a limit.
/// </summary>
public enum FiniteDomainRelation
{
    /// <summary>The sum is the limit.</summary>
    Equal,

    /// <summary>The sum is not the limit.</summary>
    NotEqual,

    /// <summary>The sum is no more than the limit.</summary>
    AtMost,
}

/// <summary>
/// That a variable of a model from 0 to 1 is 1, or that it is 0.
/// </summary>
/// <param name="Variable">The number of the variable.</param>
/// <param name="IsTrue">Whether it is 1.</param>
public readonly record struct FiniteDomainCondition(int Variable, bool IsTrue);

/// <summary>
/// A variable that the answers are asked for, in the order in which they are to be given.
/// </summary>
/// <param name="Variable">The number of the variable.</param>
/// <param name="IsFromAbove">Whether the largest value comes first.</param>
public readonly record struct FiniteDomainChoice(int Variable, bool IsFromAbove);

/// <summary>
/// A rule of a <see cref="FiniteDomainModel"/>. Variables are told by their numbers.
/// </summary>
public abstract record FiniteDomainRule;

/// <summary>
/// If every condition holds, a sum compares with a limit in the way given.
/// </summary>
/// <param name="Terms">The variables, and how many times each is counted.</param>
/// <param name="Relation">How the sum compares with the limit.</param>
/// <param name="Limit">The limit.</param>
/// <param name="When">The conditions. The rule always applies when there are none.</param>
public sealed record FiniteDomainSum(IReadOnlyList<(long Factor, int Variable)> Terms, FiniteDomainRelation Relation, long Limit, IReadOnlyList<FiniteDomainCondition> When) : FiniteDomainRule;

/// <summary>
/// At least one of some conditions holds.
/// </summary>
/// <param name="AnyOf">The conditions.</param>
public sealed record FiniteDomainClause(IReadOnlyList<FiniteDomainCondition> AnyOf) : FiniteDomainRule;

/// <summary>
/// A variable is a function of one or two others. What the function does not take, such as division by 0, is ruled out.
/// </summary>
/// <param name="Name">The function by its name in Prolog, such as <c>*</c>, <c>mod</c> or <c>abs</c>.</param>
/// <param name="Arguments">The variables it is a function of.</param>
/// <param name="Value">The variable that is its value.</param>
public sealed record FiniteDomainFunction(string Name, IReadOnlyList<int> Arguments, int Value) : FiniteDomainRule;

/// <summary>
/// No two of some variables are the same.
/// </summary>
/// <param name="Variables">The variables.</param>
public sealed record FiniteDomainAllDifferent(IReadOnlyList<int> Variables) : FiniteDomainRule;

/// <summary>
/// Some variables together are one of the rows of a table.
/// </summary>
/// <param name="Variables">The variables, one for each column.</param>
/// <param name="Rows">The rows.</param>
public sealed record FiniteDomainTable(IReadOnlyList<int> Variables, IReadOnlyList<IReadOnlyList<long>> Rows) : FiniteDomainRule;

/// <summary>
/// A variable is the one of some others that a number says.
/// </summary>
/// <param name="Index">The variable that says which, counting from 1.</param>
/// <param name="Items">The others.</param>
/// <param name="Value">The variable that is the same as the one picked.</param>
public sealed record FiniteDomainElement(int Index, IReadOnlyList<int> Items, int Value) : FiniteDomainRule;

/// <summary>
/// Each of some variables says which comes after it, counting from 1, and following them leads once through all of them and back.
/// </summary>
/// <param name="Next">The variables.</param>
public sealed record FiniteDomainCircuit(IReadOnlyList<int> Next) : FiniteDomainRule;

/// <summary>
/// No two tasks overlap: one is over when the other starts.
/// </summary>
/// <param name="Starts">When each task starts.</param>
/// <param name="Durations">How long it lasts, never less than nothing.</param>
public sealed record FiniteDomainNoOverlap(IReadOnlyList<int> Starts, IReadOnlyList<int> Durations) : FiniteDomainRule;

/// <summary>
/// Tasks never use more of something together than there is. That an end is the start and the duration together is a rule of its own.
/// </summary>
/// <param name="Starts">When each task starts.</param>
/// <param name="Durations">How long it lasts.</param>
/// <param name="Ends">When it ends.</param>
/// <param name="Uses">How much it uses.</param>
/// <param name="Limit">How much there is.</param>
public sealed record FiniteDomainCapacity(IReadOnlyList<int> Starts, IReadOnlyList<int> Durations, IReadOnlyList<int> Ends, IReadOnlyList<int> Uses, int Limit) : FiniteDomainRule;

/// <summary>
/// A problem over whole numbers as <c>label/1</c> has it: variables with the values they may have, and rules between them.
/// </summary>
public sealed class FiniteDomainModel
{
    // Beyond this a sum of a few could pass what a long holds.
    private const long Largest = 1L << 53;

    private readonly List<IReadOnlyList<(long Low, long High)>> domains = [];
    private readonly List<FiniteDomainRule> rules = [];
    private readonly List<FdCell> cells = [];

    private FiniteDomainModel(IReadOnlyList<FiniteDomainChoice> choices, bool isInOrder)
    {
        this.Choices = choices;
        this.IsInOrder = isInOrder;
    }

    /// <summary>
    /// Gets the values that each variable may have, as ranges from below.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<(long Low, long High)>> Domains => this.domains;

    /// <summary>
    /// Gets the rules, all of which hold.
    /// </summary>
    public IReadOnlyList<FiniteDomainRule> Rules => this.rules;

    /// <summary>
    /// Gets the variables whose values make an answer.
    /// </summary>
    public IReadOnlyList<FiniteDomainChoice> Choices { get; }

    /// <summary>
    /// Gets whether the answers are to come in order, the first choice counting most. Otherwise any order will do.
    /// </summary>
    public bool IsInOrder { get; }

    /// <summary>
    /// Gets the answers that have been given already, each as the values of <see cref="Choices"/>, and are not to be given again. With <see cref="IsInOrder"/>
    /// there is at most one, and only what comes after it is asked for.
    /// </summary>
    public IReadOnlyList<long[]> Given { get; private set; } = [];

    /// <summary>
    /// Gets the variable to be as small as can be, or <see langword="null"/> when every answer is asked for. Then only the first answer is looked at.
    /// </summary>
    public int? Goal { get; private set; }

    // Everything in a net that has to do with the choices. Null when there is something in it without an end, or too large.
    internal static FiniteDomainModel? Of(FdNet net, IReadOnlyList<(FdCell Cell, bool IsFromAbove)> choices, bool isInOrder, IReadOnlyList<BigInteger[]> given, FdCell? goal)
    {
        foreach (var cell in net.Cells)
        {
            cell.Index = -1;
        }
        var chosen = new List<FiniteDomainChoice>();
        var model = new FiniteDomainModel(chosen, isInOrder);
        foreach (var (cell, isFromAbove) in choices)
        {
            if (!model.TryAdd(cell))
            {
                return null;
            }
            chosen.Add(new(cell.Index, isFromAbove));
        }
        if (goal is not null)
        {
            if (!model.TryAdd(goal))
            {
                return null;
            }
            model.Goal = goal.Index;
        }

        // The list grows while it is gone through: each rule brings in the other variables it has.
        var said = new HashSet<FdLink>();
        for (var i = 0; i < model.cells.Count; i++)
        {
            if (model.cells[i] is not { Variable: not null } cell)
            {
                continue;
            }
            foreach (var link in net.LinksOf(cell))
            {
                if (!link.IsDead && said.Add(link) && (!Array.TrueForAll(link.Cells, model.TryAdd) || !link.Rule.Describe(model, link.Cells)))
                {
                    return null;
                }
            }
        }
        model.Given = [.. given.Select(static answer => Array.ConvertAll(answer, static value => (long)value))];
        return model;
    }

    // The variables of the net that are in the model, by their numbers there. Null for those that were made for the model alone.
    internal IReadOnlyList<FdCell?> Cells => this.cells;

    internal int IndexOf(FdCell cell)
    {
        // Numbers were added when the rule was looked at, like everything else in it.
        if (cell.Index < 0 || cell.Index >= this.cells.Count || !ReferenceEquals(this.cells[cell.Index], cell))
        {
            this.TryAdd(cell);
        }
        return cell.Index;
    }

    internal int NewTruth()
    {
        this.domains.Add([(0, 1)]);
        this.cells.Add(null!);
        return this.domains.Count - 1;
    }

    internal void AddClause(params FiniteDomainCondition[] anyOf) => this.rules.Add(new FiniteDomainClause(anyOf));

    internal bool AddLinear(ReadOnlySpan<FdCell> cells, BigInteger[] factors, FdRelation relation, BigInteger limit, FiniteDomainCondition[]? when)
    {
        var terms = new (long, int)[cells.Length];
        for (var i = 0; i < cells.Length; i++)
        {
            if (!IsSmall(factors[i]))
            {
                return false;
            }
            terms[i] = ((long)factors[i], this.IndexOf(cells[i]));
        }
        return IsSmall(limit) && this.AddSum(terms, relation, (long)limit, when);
    }

    internal bool AddSum((long, int)[] terms, FdRelation relation, long limit, FiniteDomainCondition[]? when)
    {
        this.rules.Add(new FiniteDomainSum(terms, relation switch { FdRelation.Equal => FiniteDomainRelation.Equal, FdRelation.NotEqual => FiniteDomainRelation.NotEqual, _ => FiniteDomainRelation.AtMost }, limit, when ?? []));
        return true;
    }

    // A truth that holds exactly when a variable is between two numbers.
    internal bool AddTruthOfRange(FdCell cell, Edge low, Edge high, int truth)
    {
        if ((low.IsFinite && !IsSmall(low.Value)) || (high.IsFinite && !IsSmall(high.Value)))
        {
            return false;
        }
        var x = this.IndexOf(cell);
        if (low == high)
        {
            this.AddSum([(1, x)], FdRelation.Equal, (long)low.Value, [new(truth, true)]);
            return this.AddSum([(1, x)], FdRelation.NotEqual, (long)low.Value, [new(truth, false)]);
        }
        var (isAbove, isBelow) = (this.NewTruth(), this.NewTruth());
        if (low.IsFinite)
        {
            this.AddSum([(-1, x)], FdRelation.AtMost, -(long)low.Value, [new(isAbove, true)]);
            this.AddSum([(1, x)], FdRelation.AtMost, (long)low.Value - 1, [new(isAbove, false)]);
        }
        else
        {
            this.AddClause(new FiniteDomainCondition(isAbove, true));
        }
        if (high.IsFinite)
        {
            this.AddSum([(1, x)], FdRelation.AtMost, (long)high.Value, [new(isBelow, true)]);
            this.AddSum([(-1, x)], FdRelation.AtMost, -(long)high.Value - 1, [new(isBelow, false)]);
        }
        else
        {
            this.AddClause(new FiniteDomainCondition(isBelow, true));
        }
        this.AddClause(new(isAbove, true), new(truth, false));
        this.AddClause(new(isBelow, true), new(truth, false));
        this.AddClause(new(isAbove, false), new(isBelow, false), new(truth, true));
        return true;
    }

    internal bool AddFunction(FdFunction function, FdCell[] cells)
    {
        var (x, z) = (this.IndexOf(cells[0]), this.IndexOf(cells[^1]));
        switch (function)
        {
            case FdFunction.NotZero:
                var isZero = this.NewTruth();
                this.AddTruthOfRange(cells[0], 0, 0, isZero);
                this.AddSum([(1, z)], FdRelation.Equal, 1, [new(isZero, true)]);
                return this.AddSum([(1, z), (-1, x)], FdRelation.Equal, 0, [new(isZero, false)]);
            case FdFunction.Positive or FdFunction.NotNegative:
                this.rules.Add(new FiniteDomainFunction("max", [x, this.IndexOf(FdNet.Constant(function is FdFunction.Positive ? 1 : 0))], z));
                return true;
        }
        var goal = (Compound)new FunctionRule(function).ToGoal(Enumerable.Repeat<Term>(new Atom("x"), cells.Length).ToArray())!;
        this.rules.Add(new FiniteDomainFunction(((Compound)goal.ArgumentSpan[0]).Name, [.. cells[..^1].Select(this.IndexOf)], z));
        return true;
    }

    internal bool AddAllDifferent(FdCell[] cells) => this.Add(new FiniteDomainAllDifferent(this.IndicesOf(cells)));

    internal bool AddTable(FdCell[] cells, BigInteger[][] rows)
        => Array.TrueForAll(rows, static row => Array.TrueForAll(row, IsSmall)) && this.Add(new FiniteDomainTable(this.IndicesOf(cells), [.. rows.Select(static row => Array.ConvertAll(row, static value => (long)value))]));

    internal bool AddElement(FdCell index, FdCell value, FdCell[] items) => this.Add(new FiniteDomainElement(this.IndexOf(index), this.IndicesOf(items), this.IndexOf(value)));

    internal bool AddCircuit(FdCell[] cells) => this.Add(new FiniteDomainCircuit(this.IndicesOf(cells)));

    internal bool AddNoOverlap(FdCell[] starts, FdCell[] durations) => this.Add(new FiniteDomainNoOverlap(this.IndicesOf(starts), this.IndicesOf(durations)));

    internal bool AddCapacity(FdCell[] starts, FdCell[] durations, FdCell[] ends, FdCell[] uses, FdCell limit)
        => this.Add(new FiniteDomainCapacity(this.IndicesOf(starts), this.IndicesOf(durations), this.IndicesOf(ends), this.IndicesOf(uses), this.IndexOf(limit)));

    private bool Add(FiniteDomainRule rule)
    {
        this.rules.Add(rule);
        return true;
    }

    private int[] IndicesOf(FdCell[] cells) => Array.ConvertAll(cells, this.IndexOf);

    private static bool IsSmall(BigInteger value) => value >= -Largest && value <= Largest;

    private bool TryAdd(FdCell cell)
    {
        if (cell.Index >= 0 && cell.Index < this.cells.Count && ReferenceEquals(this.cells[cell.Index], cell))
        {
            return true;
        }
        if (!cell.Domain.IsFinite || !IsSmall(cell.Domain.Min.Value) || !IsSmall(cell.Domain.Max.Value))
        {
            return false;
        }
        cell.Index = this.cells.Count;
        this.cells.Add(cell);
        this.domains.Add([.. cell.Domain.Ranges.Select(static range => ((long)range.Low.Value, (long)range.High.Value))]);
        return true;
    }
}
