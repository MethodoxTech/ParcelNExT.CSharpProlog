using System.Diagnostics.CodeAnalysis;

namespace CSProlog;

/// <summary>
/// The way into the engine for a predicate written in C#.
/// </summary>
internal sealed class PredicateContext(PrologEngine engine, Bindings bindings, CancellationToken cancellationToken)
{
    public CancellationToken CancellationToken { get; } = cancellationToken;

    public Term Resolve(Term term) => bindings.Resolve(term);

    public Term ResolveDeep(Term term) => bindings.ResolveDeep(term);

    public Term CopyResolved(Term term, IEnumerable<Var>? shared = null) => bindings.CopyResolved(term, shared);

    public bool IsUnifiable(Term left, Term right) => bindings.IsUnifiable(left, right);

    public int Compare(Term left, Term right) => TermOrder.Compare(bindings, left, right);

    public PrologEngine Engine => engine;

    public Term? GetGlobal(string name) => bindings.GetGlobal(name) ?? engine.Globals.GetValueOrDefault(name);

    // Undone on backtracking.
    public void SetGlobal(string name, Term value) => bindings.SetGlobal(name, value);

    // Kept on backtracking and after the query, so the value is a copy.
    public void KeepGlobal(string name, Term value)
    {
        engine.Globals[name] = bindings.CopyResolved(value);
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
