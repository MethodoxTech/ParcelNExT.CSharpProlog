using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// The clauses of a predicate, in order, with indexes that find the ones a call can match.
/// </summary>
/// <remarks>
/// <para>A running call keeps the clauses that there were when it began (the logical update view). It holds a <see cref="ClauseRange"/>: a part of
/// an array to which clauses are only ever added outside of that part, and a generation. A clause that is removed stays in the array with
/// the generation in which it went, and a range of an earlier generation still sees it. When half of an array is such clauses, a new array takes its place.</para>
/// <para>An index is made for an argument when a call first has a value there and the arguments before it did not narrow the clauses down enough.
/// It is kept up to date as clauses come and go.</para>
/// </remarks>
internal sealed class ClauseList
{
    // Looking through a few clauses is quicker than an index.
    private const int FewClauses = 8;
    private const int MaxIndexedArguments = 4;
    private const int MaxBucketsToTell = 64;

    private readonly ClauseIndex?[] indexes = new ClauseIndex?[MaxIndexedArguments];
    private ClauseDeque clauses = new();
    private int removed;
    private long generation;
    private Clause[]? live;

    public ClauseList(params IEnumerable<Clause> clauses)
    {
        foreach (var clause in clauses)
        {
            this.clauses.AddLast(clause);
            this.HasRules |= clause.Commit is not Commitment.None;
        }
    }

    // When a clause last came or went, on the clock of TableSpace.Edits.
    public long EditedAt { get; set; }

    public int Count => this.clauses.Count - this.removed;

    public bool IsEmpty => this.Count == 0;

    // Whether a clause was ever Head => Body.
    public bool HasRules { get; private set; }

    // All clauses that there are now. The same array comes back until a clause is added or removed.
    public Clause[] ToArray() => this.live ??= [.. this.clauses.All().Where(static clause => !clause.IsRemoved)];

    public void Add(Clause clause, bool atEnd)
    {
        this.live = null;
        this.HasRules |= clause.Commit is not Commitment.None;
        this.removed += this.clauses.Add(clause, atEnd);
        for (var i = 0; i < this.indexes.Length; i++)
        {
            // A clause with a variable in the argument goes to every bucket. When there are many, it is left to the next call to make the index anew.
            if (this.indexes[i] is { IsUseful: true } index && !index.Add(clause, atEnd, MaxBucketsToTell))
            {
                this.indexes[i] = null;
            }
        }
    }

    // False when the clause is gone already.
    public bool Remove(Clause clause)
    {
        if (clause.IsRemoved)
        {
            return false;
        }
        this.live = null;
        clause.RemovedIn = ++this.generation;
        this.removed++;
        if (this.removed > FewClauses && this.removed > this.clauses.Count / 2)
        {
            this.clauses = new(this.clauses.All().Where(static clause => !clause.IsRemoved));
            this.removed = 0;
            Array.Clear(this.indexes);
        }
        return true;
    }

    // The clauses that a call can match, as far as an index can tell. The goal is null for all of them.
    public ClauseRange Candidates(Compound? goal)
    {
        this.removed -= this.clauses.DropRemovedAtStart();
        var all = new ClauseRange(this.clauses.Items, this.clauses.Start, this.clauses.End, this.generation);
        if (goal is null || this.clauses.Count <= FewClauses)
        {
            return all;
        }
        var best = all;
        var arguments = goal.ArgumentSpan;
        for (var i = 0; i < arguments.Length && i < MaxIndexedArguments && best.Length > FewClauses; i++)
        {
            if (Bindings.Resolve(arguments[i]) is var argument and not Var && this.IndexOf(i) is { IsUseful: true } index
                && index.Find(argument, this.generation) is var found && found.Length < best.Length)
            {
                best = found;
            }
        }
        return best;
    }

    private ClauseIndex IndexOf(int argument)
    {
        var index = Volatile.Read(ref this.indexes[argument]);
        if (index is null || (!index.IsUseful && this.Count > index.CountWhenMade * 2))
        {
            index = new(argument, this.clauses.All().Where(static clause => !clause.IsRemoved), this.Count);

            // The library's clauses are shared by engines on different threads. They do not change, so two threads at worst make the same index.
            Volatile.Write(ref this.indexes[argument], index);
        }
        return index;
    }
}

/// <summary>
/// The clauses that a running call goes through. See <see cref="ClauseList"/>.
/// </summary>
internal readonly struct ClauseRange(object items, int start, int end, long generation)
{
    public int Start => start;

    public int End => end;

    public int Length => end - start;

    // The next clause from this place on that was there when the call began, or null. "next" is the place after it.
    public Clause? Next(ref int next)
    {
        while (next < end)
        {
            var clause = items is Clause[] array ? array[next] : Unsafe.As<Clause>(items);
            next++;
            if (clause.RemovedIn > generation)
            {
                return clause;
            }
        }
        return null;
    }

    // Each clause that was there when the range was made.
    public IEnumerable<Clause> All()
    {
        var next = start;
        while (this.Next(ref next) is { } clause)
        {
            yield return clause;
        }
    }
}

/// <summary>
/// An array that grows at both ends. What it held stays where it was for those who have a range of it: only places outside of any range are written.
/// </summary>
internal sealed class ClauseDeque
{
    public ClauseDeque(params IEnumerable<Clause> clauses)
    {
        this.Items = [.. clauses];
        this.End = this.Items.Length;
    }

    public Clause[] Items { get; private set; }

    public int Start { get; private set; }

    public int End { get; private set; }

    public int Count => this.End - this.Start;

    // The first place that was ever used. A range that was given out earlier can begin here, before the clauses that were dropped.
    private int firstUsed;

    public IEnumerable<Clause> All() => new ArraySegment<Clause>(this.Items, this.Start, this.Count);

    // Gives how many dropped clauses are in the array again.
    public int Add(Clause clause, bool atEnd)
    {
        if (atEnd)
        {
            this.AddLast(clause);
            return 0;
        }
        return this.AddFirst(clause);
    }

    public void AddLast(Clause clause)
    {
        if (this.End == this.Items.Length)
        {
            this.Grow(this.Start > 0 ? 0.25 : 0.0);
        }
        this.Items[this.End++] = clause;
    }

    // Clauses that were dropped at the start are between the new one and the rest again, since an earlier range can still need their places.
    private int AddFirst(Clause clause)
    {
        if (this.firstUsed == 0)
        {
            this.Grow(0.75);
        }
        var dropped = this.Start - this.firstUsed;
        this.Items[--this.firstUsed] = clause;
        this.Start = this.firstUsed;
        return dropped;
    }

    // How many removed clauses it dropped. A program that uses a predicate as a queue removes clauses only here.
    public int DropRemovedAtStart()
    {
        var before = this.Start;
        while (this.Start < this.End && this.Items[this.Start].IsRemoved)
        {
            this.Start++;
        }
        return this.Start - before;
    }

    // Doubles the room, with this share of what is free at the start.
    private void Grow(double shareAtStart)
    {
        var free = Math.Max(4, this.Count);
        var start = (int)Math.Ceiling(free * shareAtStart);
        var items = new Clause[this.Count + free];
        Array.Copy(this.Items, this.Start, items, start, this.Count);
        (this.Items, this.End, this.Start, this.firstUsed) = (items, start + this.Count, start, start);
    }
}

/// <summary>
/// Finds clauses by the value of one argument of the head: a constant itself, and a compound by its name and arity.
/// </summary>
internal sealed class ClauseIndex
{
    private readonly int argument;

    // A bucket is a Clause, or a ClauseDeque once there are more. It holds the clauses with this value, and those with a variable, in order.
    private readonly Dictionary<Term, object> buckets = new(ByKey.Instance);

    // The clauses with a variable in the argument, which match any value.
    private readonly ClauseDeque withVariable = new();

    public ClauseIndex(int argument, IEnumerable<Clause> clauses, int count)
    {
        this.argument = argument;
        this.CountWhenMade = count;
        foreach (var clause in clauses)
        {
            this.Add(clause, atEnd: true, int.MaxValue);
        }

        // When most clauses have the same value, or a variable, looking there gains nothing, and keeping the index only costs.
        this.IsUseful = this.buckets.Count > 1 && this.withVariable.Count < count / 2;
        if (!this.IsUseful)
        {
            this.buckets = [];
            this.withVariable = new();
        }
    }

    public int CountWhenMade { get; }

    public bool IsUseful { get; } = true;

    // False when the clause belongs in more buckets than the limit, and was not added.
    public bool Add(Clause clause, bool atEnd, int bucketLimit)
    {
        var key = ((Compound)clause.Head).ArgumentSpan[this.argument];
        if (key is Var)
        {
            if (this.buckets.Count > bucketLimit)
            {
                return false;
            }
            this.withVariable.Add(clause, atEnd);
            foreach (var value in this.buckets.Keys.ToArray())
            {
                this.AddTo(value, clause, atEnd);
            }
            return true;
        }
        this.AddTo(key, clause, atEnd);
        return true;
    }

    public ClauseRange Find(Term value, long generation) => this.buckets.TryGetValue(value, out var bucket)
        ? bucket is Clause clause ? new(clause, 0, 1, generation) : RangeOf((ClauseDeque)bucket, generation)
        : RangeOf(this.withVariable, generation);

    private static ClauseRange RangeOf(ClauseDeque clauses, long generation)
    {
        clauses.DropRemovedAtStart();
        return new(clauses.Items, clauses.Start, clauses.End, generation);
    }

    private void AddTo(Term key, Clause clause, bool atEnd)
    {
        ref var bucket = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(this.buckets, key, out var exists);
        if (!exists && this.withVariable.Count == 0)
        {
            bucket = clause;
            return;
        }
        var clauses = bucket switch
        {
            null => new ClauseDeque(this.withVariable.All()),
            Clause only => new ClauseDeque(only),
            _ => (ClauseDeque)bucket,
        };
        clauses.Add(clause, atEnd);
        bucket = clauses;
    }

    private sealed class ByKey : IEqualityComparer<Term>
    {
        public static ByKey Instance { get; } = new();

        public bool Equals(Term? x, Term? y) => (x, y) switch
        {
            (Compound compoundX, Compound compoundY) => compoundX.ArgumentSpan.Length == compoundY.ArgumentSpan.Length && compoundX.Name == compoundY.Name,
            (null, _) or (_, null) or (Compound, _) or (_, Compound) => ReferenceEquals(x, y),
            _ => x.Equals(y),
        };

        public int GetHashCode(Term term) => term is Compound compound ? HashCode.Combine(compound.Name, compound.ArgumentSpan.Length) : term.GetHashCode();
    }
}
