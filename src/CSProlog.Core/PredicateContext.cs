using System.Diagnostics.CodeAnalysis;

namespace CSProlog;

/// <summary>
/// The way into the engine for a predicate written in C#.
/// </summary>
internal sealed class PredicateContext(PrologEngine engine, Bindings bindings, CancellationToken cancellationToken)
{
    public CancellationToken CancellationToken { get; } = cancellationToken;

    public Bindings Bindings => bindings;

    // What the table that is being worked out depends on. A predicate that reads clauses itself adds them.
    public TableUses? TableUses { get; set; }

    // Set by Last, and read by the machine.
    public bool IsLast { get; set; }

    // Set by Continue, and read by the machine.
    public Term? Next { get; set; }

    // Says that this answer is the last one of a predicate that can have many, so that the machine leaves no choice behind for it.
    // Such a choice would keep what the program has left behind in memory: a recursion through append/3 would grow with every step.
    public bool Last(bool succeeds)
    {
        this.IsLast = succeeds;
        return succeeds;
    }

    // Lets a predicate that succeeds at most once leave the rest to a goal, which runs after it.
    public bool Continue(Term goal)
    {
        this.Next = goal;
        return true;
    }

    public Var NewVariable() => bindings.NewVariable();

    public Term Resolve(Term term) => Bindings.Resolve(term);

    public Term ResolveDeep(Term term) => bindings.ResolveDeep(term);

    public Term CopyResolved(Term term, IEnumerable<Var>? shared = null, bool attributes = false) => bindings.CopyResolved(term, shared, attributes);

    // Without asking the attributes of the variables.
    public bool IsUnifiable(Term left, Term right) => bindings.IsUnifiable(left, right, out _);

    public int Compare(Term left, Term right) => TermOrder.Compare(bindings, left, right);

    public PrologEngine Engine => engine;

    // What nb_setval/2 kept belongs to no query, so a query that could bind something in it gets a copy.
    public Term? GetGlobal(string name) => bindings.GetGlobal(name)
        ?? (engine.Globals.TryGetValue(name, out var kept) ? kept.IsGround ? kept.Value : bindings.CopyResolved(kept.Value) : null);

    // Undone on backtracking.
    public void SetGlobal(string name, Term value) => bindings.SetGlobal(name, value);

    // Kept on backtracking and after the query, so the value is a copy.
    public void KeepGlobal(string name, Term value)
    {
        var copy = bindings.CopyResolved(value);
        engine.Globals[name] = (copy, !TermWalker.ContainsVariable(copy));
        engine.Touch();
        if (bindings.GetGlobal(name) is not null)
        {
            bindings.SetGlobal(name, null);
        }
    }

    public bool Unify(Term left, Term right) => bindings.Unify(left, right);

    public bool UnifyWithOccursCheck(Term left, Term right) => bindings.Unify(left, right, occursCheck: true);

    public T GetState<T>() where T : class => engine.GetState<T>();

    public bool TryGetState<T>([NotNullWhen(true)] out T? state) where T : class => engine.TryGetState(out state);
}
