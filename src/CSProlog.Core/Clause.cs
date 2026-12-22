namespace CSProlog;

/// <summary>
/// A clause in the database, kept as its head and body.
/// </summary>
internal sealed class Clause
{
    // Up to this many variables are looked up one by one, which is quicker than a dictionary.
    private const int FewVariables = 12;

    private readonly Var[] variables;
    private readonly Dictionary<Var, int>? variableIndexes;
    private readonly Term? firstArgument;

    public Clause(Term head, Term body, Commitment commit = Commitment.None)
    {
        this.Head = head;
        this.Body = body;
        this.Commit = commit;
        this.variables = [.. TermWalker.CollectVariables(new Compound(":-", head, body))];
        if (this.variables.Length > FewVariables)
        {
            this.variableIndexes = new(ReferenceEqualityComparer.Instance);
            for (var i = 0; i < this.variables.Length; i++)
            {
                this.variableIndexes.Add(this.variables[i], i);
            }
        }
        if (this.variables.Length > 0)
        {
            Compound.MarkGroundParts(head);
            Compound.MarkGroundParts(body);
        }
        this.firstArgument = head is Compound compound ? compound.ArgumentSpan[0] : null;
    }

    // The generation of its predicate in which the clause was removed. See ClauseList.
    public long RemovedIn { get; set; } = long.MaxValue;

    public bool IsRemoved => this.RemovedIn != long.MaxValue;

    // What kind of clause it is. The body of a rule with a guard is the conjunction of the guard and what follows it.
    public Commitment Commit { get; }

    public Term Head { get; }

    public Term Body { get; }

    // Whether the head can match a goal with this first argument, which is not a variable, going by its kind, value, or name and arity only.
    public bool MayMatch(Term goalArgument)
        => (this.firstArgument, goalArgument) switch
        {
            (Var, _) => true,
            (Atom own, Atom given) => own.Name == given.Name,
            (Integer own, Integer given) => own.Value == given.Value,
            (Rational own, Rational given) => own.Equals(given),
            (Float own, Float given) => own.Equals(given),
            (PrologString own, PrologString given) => own.Text == given.Text,
            (Compound own, Compound given) => own.ArgumentSpan.Length == given.ArgumentSpan.Length && own.Name == given.Name,
            _ => false,
        };

    // Each call of a clause needs its own fresh variables. Parts without variables are shared, not copied.
    public (Term Head, Term Body) Rename(Bindings bindings)
    {
        if (this.variables.Length == 0)
        {
            return (this.Head, this.Body);
        }
        var fresh = new Var?[this.variables.Length];
        return (this.Rename(this.Head, fresh, bindings), this.Rename(this.Body, fresh, bindings));
    }

    // This is most of what a call costs, and a clause has no bindings to follow, so it does not use TermWalker.
    // It loops on the last argument, so that a long list does not overflow the stack: the array of a new compound gets its last element in the next round.
    private Term Rename(Term term, Var?[] fresh, Bindings bindings)
    {
        if (!DeepRecursion.HasRoom())
        {
            return DeepRecursion.Continue((this, term, fresh, bindings), static state => state.Item1.Rename(state.term, state.fresh, state.bindings));
        }
        Term? result = null;
        Term[]? unfinished = null;
        while (true)
        {
            Term[]? arguments = null;
            var renamed = term;
            if (term is Var variable)
            {
                ref var own = ref fresh[this.IndexOf(variable)];
                renamed = own ??= bindings.NewVariable(variable);
            }
            else if (term is Compound { IsKnownGround: false } compound)
            {
                var source = compound.ArgumentSpan;
                arguments = new Term[source.Length];
                for (var i = 0; i < source.Length - 1; i++)
                {
                    arguments[i] = source[i] is Atom or Integer ? source[i] : this.Rename(source[i], fresh, bindings);
                }
                renamed = Compound.CreateOwned(compound.Name, arguments);
                term = source[^1];
            }
            if (unfinished is null)
            {
                result = renamed;
            }
            else
            {
                unfinished[^1] = renamed;
            }
            if (arguments is null)
            {
                return result!;
            }
            unfinished = arguments;
        }
    }

    private int IndexOf(Var variable)
    {
        if (this.variableIndexes is not null)
        {
            return this.variableIndexes[variable];
        }
        var i = 0;
        while (!ReferenceEquals(this.variables[i], variable))
        {
            i++;
        }
        return i;
    }
}

/// <summary>
/// When a call that a clause matches gives up the clauses after it.
/// </summary>
internal enum Commitment
{
    /// <summary>An ordinary clause, <c>Head :- Body</c>: only a cut does.</summary>
    None,

    /// <summary>A rule, <c>Head => Body</c>: as soon as the head matches.</summary>
    AtOnce,

    /// <summary>A rule with a guard, <c>Head, Guard => Body</c>: when the guard succeeds.</summary>
    AfterGuard,
}
