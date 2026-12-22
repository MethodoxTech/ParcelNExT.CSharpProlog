using System.Numerics;

namespace CSProlog;

/// <summary>
/// Which variable a search takes next.
/// </summary>
internal enum FdSelection
{
    Leftmost,
    FirstFail,
    MostConstrained,
    Smallest,
    Largest,
}

/// <summary>
/// How a search divides the values of the variable it has taken.
/// </summary>
internal enum FdBranching
{
    Step,
    Enumerate,
    Bisect,
}

/// <summary>
/// The search of <c>labeling/2</c>: a value for each of some variables, in every way there is.
/// </summary>
/// <remarks>
/// It tries values and follows the rules, as SWI-Prolog's does, and gives the answers in the same order. Most searches are over in a moment that way. One that
/// has failed too often takes turns with the <see cref="FiniteDomainSearch"/> that the host has given the engine, if there is one: the next answer is that of
/// whichever comes to it first. The turns are counted in dead ends and not in time, so that the same question always has the same answers in the same order.
/// </remarks>
internal sealed class FdLabeling(PredicateContext context, FdSelection selection, bool isFromAbove, FdBranching branching)
{
    private readonly FdNet net = new(context) { IsSearching = true };
    private readonly List<FdCell> variables = [];
    private readonly List<FdCell> goals = [];
    private readonly HashSet<BigInteger[]> given = new(new SameValues());
    private readonly FiniteDomainSearch? search = context.GetState<SyntaxState>().FiniteDomainSearch;
    private readonly int patience = context.GetState<SyntaxState>().SearchPatience;
    private int failures;
    private int nextTurn;
    private FiniteDomainModel? model;
    private IEnumerator<long[]?>? rival;

    // Set when the other search has no way to say the problem.
    private bool isHopeless;

    // Set when the last answer is the best there is.
    private bool isProved;

    // The variables, each of which must have a first and a last value, and what is to be as small as can be, the first one first.
    public bool TryBegin(Term list, IEnumerable<(Term Expression, bool IsLargest)> objectives)
    {
        var poster = new FdPoster(this.net);
        foreach (var cell in ListShape.RequireProper(context, list).ConvertAll(this.net.CellOf))
        {
            if (!cell.Domain.IsFinite)
            {
                throw PrologErrors.InstantiationError();
            }
            if (cell.Variable is not null)
            {
                this.variables.Add(cell);
            }
        }
        foreach (var (expression, isLargest) in objectives)
        {
            this.goals.Add(poster.CellOfExpression(isLargest ? new Compound("-", expression) : expression));
        }
        this.net.Load(this.variables.Concat(this.goals));
        return this.net.Propagate();
    }

    public IEnumerable<bool> Run()
    {
        foreach (var _ in this.Best(0))
        {
            this.net.CommitCells();
            yield return true;
        }
    }

    // The answers for which the first goals have the values they have, the better ones of the other goals first.
    private IEnumerable<bool> Best(int goal)
    {
        if (goal == this.goals.Count)
        {
            this.BeginProblem();
            foreach (var _ in this.Answers(null))
            {
                yield return true;
            }
            yield break;
        }
        var start = this.net.Mark;
        while (this.Least(this.goals[goal]) is { } least)
        {
            var mark = this.net.Mark;
            if (this.net.Fix(this.goals[goal], least) && this.net.Propagate())
            {
                foreach (var _ in this.Best(goal + 1))
                {
                    yield return true;
                }
            }
            this.net.UndoTo(mark);
            if (!this.net.AtLeast(this.goals[goal], least + 1) || !this.net.Propagate())
            {
                break;
            }
        }
        this.net.UndoTo(start);
    }

    // The smallest value a goal can have, or null when there is no answer left. Each answer found has to be bettered.
    private BigInteger? Least(FdCell goal)
    {
        var start = this.net.Mark;
        BigInteger? least = null;
        this.BeginProblem();
        while (true)
        {
            var isFound = false;
            foreach (var _ in this.Answers(goal))
            {
                if (!goal.IsFixed)
                {
                    throw PrologErrors.InstantiationError();
                }
                (isFound, least) = (true, goal.Value);
                break;
            }
            this.net.UndoTo(start);
            if (!isFound || this.isProved || !this.net.AtMost(goal, least!.Value - 1) || !this.net.Propagate())
            {
                this.isProved = false;
                this.net.UndoTo(start);
                return least;
            }
        }
    }

    // Every way to give the variables values. With a goal the caller wants the first one only.
    private IEnumerable<bool> Answers(FdCell? goal)
    {
        var start = this.net.Mark;
        var choices = new Stack<(int Mark, FdCell Cell, IntegerSet Others)>();
        while (true)
        {
            var isRivals = false;
            if (this.failures >= this.nextTurn && this.HasRival(start, goal))
            {
                if (!this.rival!.MoveNext())
                {
                    break;
                }
                this.nextTurn = this.failures + (2 * this.patience);
                if (this.rival.Current is { } answer)
                {
                    if (goal is not null)
                    {
                        // It is the best there is, which may be the one that was found here before.
                        this.net.UndoTo(start);
                        if (goal.Domain.Contains(answer[this.model!.Goal!.Value]))
                        {
                            this.Take(answer);
                            this.isProved = true;
                            yield return true;
                        }
                        break;
                    }
                    if (selection is not FdSelection.Leftmost)
                    {
                        var steps = this.net.Rewind(start);
                        this.Take(answer);
                        this.given.Add([.. this.variables.Select(static cell => cell.Value)]);
                        yield return true;
                        this.net.UndoTo(start);
                        this.net.Replay(steps);
                        continue;
                    }
                    this.JumpTo(answer, start, choices);
                    isRivals = true;
                }
            }
            if (this.Select() is not { } cell)
            {
                var isNew = true;
                if (goal is null && this.search is not null)
                {
                    BigInteger[] values = [.. this.variables.Select(static cell => cell.Value)];
                    if (selection is FdSelection.Leftmost)
                    {
                        // In order, the last one says where to go on. In any other, all of them have to be left out.
                        this.given.Clear();
                    }
                    isNew = this.given.Add(values);
                    if (isNew && !isRivals)
                    {
                        // The other search is behind now.
                        this.rival = null;
                        this.nextTurn = this.failures + this.patience;
                    }
                }
                if (isNew)
                {
                    yield return true;
                }
                if (!this.TryNext(choices, isFailure: !isNew))
                {
                    break;
                }
                continue;
            }
            var first = this.FirstOf(cell.Domain);
            choices.Push((this.net.Mark, cell, cell.Domain.Intersect(first.Complement())));
            if ((!this.net.Restrict(cell, first) || !this.net.Propagate()) && !this.TryNext(choices, isFailure: true))
            {
                break;
            }
        }
        this.net.UndoTo(start);
    }

    private void BeginProblem()
    {
        this.given.Clear();
        this.rival = null;
        // Every problem gets some patience of its own, however much was lost over those before it.
        this.nextTurn = Math.Max(this.patience, this.failures + (this.patience / 4));
    }

    // Whether there is another search to take turns with. If there is none yet, it begins where this one began.
    private bool HasRival(int start, FdCell? goal)
    {
        if (this.rival is null && !this.isHopeless && this.search is not null)
        {
            var steps = this.net.Rewind(start);
            this.model = FiniteDomainModel.Of(this.net, [.. this.variables.Select(cell => (cell, isFromAbove))], selection is FdSelection.Leftmost, [.. this.given], goal);
            this.rival = this.model is null ? null : this.search(this.model, context.CancellationToken)?.GetEnumerator();
            this.isHopeless = this.rival is null;
            this.net.Replay(steps);
        }
        return this.rival is not null;
    }

    private void Take(long[] answer)
    {
        for (var i = 0; i < this.variables.Count; i++)
        {
            if (!this.net.Fix(this.variables[i], answer[this.model!.Choices[i].Variable]))
            {
                throw Disagreement();
            }
        }
        if (!this.net.Propagate())
        {
            throw Disagreement();
        }
    }

    // As if this search had come to an answer by itself, with only what comes after it left to try. The variables have to be taken in order.
    private void JumpTo(long[] answer, int start, Stack<(int Mark, FdCell Cell, IntegerSet Others)> choices)
    {
        this.net.UndoTo(start);
        choices.Clear();
        for (var i = 0; i < this.variables.Count; i++)
        {
            var cell = this.variables[i];
            var value = answer[this.model!.Choices[i].Variable];
            var others = isFromAbove ? cell.Domain.AtMost(value - 1) : cell.Domain.AtLeast(value + 1);
            if (!others.IsEmpty)
            {
                choices.Push((this.net.Mark, cell, others));
            }
            if (!this.net.Fix(cell, value) || !this.net.Propagate())
            {
                throw Disagreement();
            }
        }
    }

    private static InvalidOperationException Disagreement() => new("The search gave an answer that breaks a rule of the problem it was given.");

    // Goes back to the last choice with something left of it, and takes that.
    private bool TryNext(Stack<(int Mark, FdCell Cell, IntegerSet Others)> choices, bool isFailure)
    {
        this.failures += isFailure ? 1 : 0;
        while (choices.TryPop(out var choice))
        {
            this.net.UndoTo(choice.Mark);
            if (branching is FdBranching.Enumerate)
            {
                // The same variable again, whichever would be next by now.
                var next = this.FirstOf(choice.Others);
                if (choice.Others.Intersect(next.Complement()) is { IsEmpty: false } others)
                {
                    choices.Push(choice with { Others = others });
                }
                if (this.net.Restrict(choice.Cell, next) && this.net.Propagate())
                {
                    return true;
                }
            }
            else if (this.net.Restrict(choice.Cell, choice.Others) && this.net.Propagate())
            {
                return true;
            }
            this.failures++;
        }
        return false;
    }

    // What is tried first of the values of a variable: one of them, or half.
    private IntegerSet FirstOf(IntegerSet domain)
    {
        if (branching is not FdBranching.Bisect)
        {
            return IntegerSet.Of(isFromAbove ? domain.Max.Value : domain.Min.Value);
        }
        var middle = Arithmetic.FloorDivide(domain.Min.Value + domain.Max.Value, 2);
        return isFromAbove ? domain.AtLeast(middle + 1) : domain.AtMost(middle);
    }

    // The next variable without a value, or null when there is none.
    private FdCell? Select()
    {
        FdCell? best = null;
        foreach (var cell in this.variables)
        {
            if (!cell.IsFixed && (best is null || this.IsBefore(cell, best)))
            {
                best = cell;
                if (selection is FdSelection.Leftmost)
                {
                    break;
                }
            }
        }
        return best;
    }

    private bool IsBefore(FdCell cell, FdCell best) => selection switch
    {
        FdSelection.FirstFail => cell.Domain.Size < best.Domain.Size,
        FdSelection.MostConstrained => cell.Domain.Size.CompareTo(best.Domain.Size) is var order && (order < 0 || (order == 0 && this.CountOf(cell) > this.CountOf(best))),
        FdSelection.Smallest => cell.Domain.Min < best.Domain.Min,
        FdSelection.Largest => cell.Domain.Max > best.Domain.Max,
        _ => false,
    };

    private int CountOf(FdCell cell) => this.net.LinksOf(cell).Count(static link => !link.IsDead);

    private sealed class SameValues : IEqualityComparer<BigInteger[]>
    {
        public bool Equals(BigInteger[]? x, BigInteger[]? y) => x.AsSpan().SequenceEqual(y);

        public int GetHashCode(BigInteger[] values)
        {
            var hash = default(HashCode);
            foreach (var value in values)
            {
                hash.Add(value);
            }
            return hash.ToHashCode();
        }
    }
}
