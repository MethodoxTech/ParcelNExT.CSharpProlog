namespace CSProlog;

/// <summary>
/// A library of the engine's own that keeps something in the attributes of variables, under a name of its own.
/// </summary>
internal abstract class AttributeModule
{
    // The goal that is asked when a variable with the attribute was bound to something else.
    public abstract Term Hook(Term value, Term other);

    // Whether the constraints of a variable can be said without the other variables that they lead to, so that an answer need not name those.
    public virtual bool LeavesOut => false;

    // Says what the attribute of a variable asks for, as goals. One function serves all the variables of an answer, so it can say what is between two of them once.
    // "wanted" are the variables that the answer names anyway, or null when it names all that there are.
    public abstract Func<Var, Term, IEnumerable<Term>> Residue(PredicateContext context, IReadOnlySet<Var>? wanted);
}
