namespace CSProlog;

/// <summary>
/// What becomes of an argument of a tabled predicate when a call has one more answer.
/// </summary>
internal enum TableModeKind
{
    /// <summary>Answers that differ here are different answers.</summary>
    Index,

    /// <summary>The least value is kept, in the standard order of terms.</summary>
    Least,

    /// <summary>The greatest value is kept.</summary>
    Greatest,

    /// <summary>The value that came first is kept.</summary>
    First,

    /// <summary>A predicate makes one value of the one kept and the new one: <c>Predicate(Kept, New, Result)</c>.</summary>
    Join,

    /// <summary>The new value is kept when a predicate holds: <c>Predicate(Kept, New)</c>.</summary>
    Prefer,
}

/// <summary>
/// The mode of one argument in <c>:- table path(_, _, min)</c>.
/// </summary>
internal sealed record TableMode(TableModeKind Kind, string? Predicate = null)
{
    public static TableMode Index { get; } = new(TableModeKind.Index);
}

/// <summary>
/// Says that a predicate is tabled, by <c>:- table</c>.
/// </summary>
/// <param name="modes">The mode of each argument, or null when every argument is an index.</param>
internal sealed class TableDeclaration(TableMode[]? modes)
{
    public TableMode[]? Modes { get; } = modes;
}

/// <summary>
/// One answer of a table: a value for each variable of the call.
/// </summary>
/// <remarks>The variables that are left in it are the numbered ones of the <see cref="TableSpace"/>, so that two answers that differ only in the names of variables are equal.</remarks>
internal sealed class TableAnswer(Term[] values, Term? residue, bool isGround, bool isUncertain)
{
    public Term[] Values { get; } = values;

    // The goals that put the attributes back on the variables, such as dif(X, a), or null.
    public Term? Residue { get; } = residue;

    public bool IsGround { get; } = isGround;

    // The answer is neither true nor false, because it goes round through a negation.
    public bool IsUncertain { get; } = isUncertain;

    // A better answer has taken its place, further down the list.
    public bool IsReplaced { get; set; }

    // The run of the clauses that last came to this answer.
    public int Run { get; set; }

    // In that run, the arguments with a mode whose value it came to.
    public ulong Confirmed { get; set; }
}

/// <summary>
/// The answers of one call of a tabled predicate, and of every call that differs from it only in the names of variables.
/// </summary>
/// <remarks>
/// <para>While a table is not finished, a call that needs it reads the answers that there are, and goes on reading while more come. One that has read them all and
/// went on without an answer that comes later is outdated, and its clauses run again. When no call is outdated, the answers are complete:
/// every clause has run with all of them.</para>
/// <para>This is linear tabling. The other way is to put aside the rest of each clause that waits and to take it up for every new answer. That runs no clause twice, but it
/// has to copy the rest of the clause, and what a cut in it means is lost.</para>
/// </remarks>
internal sealed class Table(Term variant, PredicateIndicator indicator, UserPredicate predicate, TableMode?[]? modes, int index, int depth, long startedAt)
{
    private Dictionary<Term, TableAnswer> places = [];
    private Dictionary<Term, TableAnswer>? estimatePlaces;
    private Dictionary<Term, TableAnswer>? earlierPlaces;

    // The readers that came to the end of the answers, each with the run it did that in.
    private readonly Dictionary<Table, int> waiting = new(ReferenceEqualityComparer.Instance);

    // Those that were cut off before the end. Only an answer that takes the place of another concerns them.
    private readonly Dictionary<Table, int> satisfied = new(ReferenceEqualityComparer.Instance);

    // The call, with numbered variables.
    public Term Variant { get; } = variant;

    public PredicateIndicator Indicator { get; } = indicator;

    public UserPredicate Predicate { get; } = predicate;

    // For each variable of the call, its mode when it is one of the arguments that have one. Null when none has.
    public TableMode?[]? Modes { get; } = modes;

    // The depth of the first call, for the tracer.
    public int Depth { get; } = depth;

    public long StartedAt { get; } = startedAt;

    public List<TableAnswer> Answers { get; private set; } = [];

    // What its answers depend on. It is known when the table is finished.
    public TableBasis? Basis { get; private set; }

    public bool IsFinished => this.Basis is not null;

    // The place among the unfinished tables, and the lowest place of one that this one waits for.
    public int Index { get; } = index;

    public int Low { get; set; } = index;

    public TableUses Uses { get; } = new();

    // How often its clauses have run.
    public int Run { get; private set; }

    public bool IsOutdated { get; set; }

    // An exception has left it unfinished for good.
    public bool IsAbandoned { get; set; }

    // Whether its clauses decided something by the lack of an answer of an unfinished table, which takes an estimate. See Machine.StartRound.
    public bool UsesEstimate { get; set; }

    // Whether that was a negation.
    public bool NeedsNegation { get; set; }

    // The answers of the round before.
    public IReadOnlyList<TableAnswer>? Estimate { get; private set; }

    public int Rounds { get; set; }

    public void BeginRun()
    {
        this.Run++;
        this.IsOutdated = false;
    }

    public TableAnswer? Find(Term key) => this.places.GetValueOrDefault(key);

    // Adds an answer, in the place of the one that has the same key, and gives the readers that went on without it.
    public IEnumerable<Table> Add(Term key, TableAnswer answer)
    {
        var replaced = this.Find(key);
        this.places[key] = answer;
        this.Answers.Add(answer);
        var readers = Current(this.waiting);
        if (replaced is not null)
        {
            replaced.IsReplaced = true;
            readers.AddRange(Current(this.satisfied));
        }
        return readers;

        static List<Table> Current(Dictionary<Table, int> readers)
        {
            List<Table> current = [];
            foreach (var (reader, run) in readers)
            {
                if (reader.Run == run)
                {
                    current.Add(reader);
                }
            }
            readers.Clear();
            return current;
        }
    }

    // The reader went on after the last answer, or was cut off before it.
    public void Leave(Table reader, bool atEnd) => (atEnd ? this.waiting : this.satisfied)[reader] = reader.Run;

    // Whether the last round came to the answers that it was given as an estimate.
    public bool IsSettled => this.IsSameAs(this.estimatePlaces);

    // Whether the last round came to the answers of the one before the last. Then the rounds go on like this forever.
    public bool IsBackAgain => this.IsSameAs(this.earlierPlaces);

    private bool IsSameAs(Dictionary<Term, TableAnswer>? others) => others?.Count == this.places.Count && this.places.All(place =>
        others.TryGetValue(place.Key, out var other) && other.IsUncertain == place.Value.IsUncertain && (this.Modes is null || other.Values.SequenceEqual(place.Value.Values)));

    public void BeginRound()
    {
        this.Answers.RemoveAll(static answer => answer.IsReplaced);
        this.Estimate = this.Answers;
        this.earlierPlaces = this.estimatePlaces;
        this.estimatePlaces = this.places;
        this.Answers = [];
        this.places = [];
        this.waiting.Clear();
        this.satisfied.Clear();
        this.UsesEstimate = false;
    }

    public void Finish(TableBasis basis)
    {
        this.Answers.RemoveAll(static answer => answer.IsReplaced);
        this.Answers.TrimExcess();
        this.Basis = basis;
        this.places = [];
        this.Estimate = null;
        this.estimatePlaces = null;
        this.earlierPlaces = null;
        this.waiting.Clear();
        this.satisfied.Clear();
        this.waiting.TrimExcess();
        this.satisfied.TrimExcess();
    }
}

/// <summary>
/// The predicates that an unfinished table has called, itself or through a table that was finished.
/// </summary>
internal sealed class TableUses
{
    private ClauseList? last;

    public List<ClauseList> Lists { get; private set; } = [];

    public List<TableBasis> Bases { get; private set; } = [];

    // Called for each call of a clause, so the usual case, the same one again, comes first. A program has few predicates.
    public void Add(ClauseList clauses)
    {
        if (ReferenceEquals(this.last, clauses))
        {
            return;
        }
        this.last = clauses;
        if (!this.Lists.Contains(clauses))
        {
            this.Lists.Add(clauses);
        }
    }

    public void Add(TableBasis basis)
    {
        if (!this.Bases.Contains(basis))
        {
            this.Bases.Add(basis);
        }
    }

    public void Clear()
    {
        this.last = null;
        this.Lists = [];
        this.Bases = [];
    }
}

/// <summary>
/// The predicates that the answers of finished tables were worked out from. The answers hold as long as no clause of these comes or goes.
/// </summary>
/// <param name="lists">The clauses of the predicates.</param>
/// <param name="edits">What <see cref="TableSpace.Edits"/> was when the work began.</param>
internal sealed class TableBasis(ClauseList[] lists, long edits)
{
    // The clock when the answers were last known to hold, or -1 when they do not any more.
    private long checkedAt = -2;

    public ClauseList[] Lists { get; } = lists;

    public bool HoldsAt(long now)
    {
        if (this.checkedAt == now)
        {
            return true;
        }
        if (this.checkedAt == -1 || Array.Exists(this.Lists, clauses => clauses.EditedAt > edits))
        {
            this.checkedAt = -1;
            return false;
        }
        this.checkedAt = now;
        return true;
    }
}

/// <summary>
/// The finished tables of an engine.
/// </summary>
/// <remarks>A query that changes no clause changes these all the same, and a host can run several such queries at once, so there is a lock.</remarks>
internal sealed class TableSpace
{
    private readonly Lock gate = new();
    private readonly Dictionary<Term, Table> finished = [];
    private readonly List<Var> numbered = [];
    private long clearedAt;

    // How many changes there were to the clauses of any predicate, or to which predicates there are.
    public long Edits { get; private set; }

    // How many answers all of these have.
    public long Answers { get; private set; }

    public void Edit(ClauseList clauses) => clauses.EditedAt = ++this.Edits;

    // The finished table of a call, unless a clause that it depends on has changed since.
    public Table? Find(Term variant)
    {
        lock (this.gate)
        {
            if (!this.finished.TryGetValue(variant, out var table))
            {
                return null;
            }
            if (table.Basis!.HoldsAt(this.Edits))
            {
                return table;
            }
            this.finished.Remove(variant);
            this.Answers -= table.Answers.Count;
            return null;
        }
    }

    // Keeps a table for later calls, unless something has changed since it was begun.
    public void Add(Table table)
    {
        lock (this.gate)
        {
            if (table.StartedAt >= this.clearedAt && table.Basis!.HoldsAt(this.Edits))
            {
                this.Answers += table.Answers.Count - (this.finished.GetValueOrDefault(table.Variant)?.Answers.Count ?? 0);
                this.finished[table.Variant] = table;
            }
        }
    }

    // For what no list of clauses tells, such as a predicate that is there from now on.
    public void Clear()
    {
        lock (this.gate)
        {
            this.clearedAt = ++this.Edits;
            this.finished.Clear();
            this.Answers = 0;
        }
    }

    // The variable that stands for the one with this number, from 0, in a term where the names of variables make no difference.
    public Var Numbered(int number)
    {
        lock (this.gate)
        {
            while (this.numbered.Count <= number)
            {
                this.numbered.Add(Var.Create(this.numbered.Count + 1));
            }
            return this.numbered[number];
        }
    }
}

/// <summary>
/// One call of a tabled predicate.
/// </summary>
/// <param name="Variant">The call with numbered variables, which is the key of its table.</param>
/// <param name="Variables">Its own variables, in the order of the numbers.</param>
/// <param name="Given">For each argument with a mode, the variable that takes its place in the call and what was given.</param>
/// <param name="Box">The box of the call when it is traced.</param>
internal sealed record TableCall(Term Variant, List<Var> Variables, List<(Var Variable, Term Given)>? Given, TraceBox? Box);
