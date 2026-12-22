namespace CSProlog;

/// <summary>
/// Walks through terms without deep recursion on list tails.
/// </summary>
internal static class TermWalker
{
    public static List<Var> CollectVariables(Term term)
    {
        var variables = new List<Var>();
        var seen = new HashSet<Var>();
        var pending = new Stack<Term>();
        pending.Push(term);
        while (pending.TryPop(out var current))
        {
            switch (current)
            {
                case Var variable:
                    if (seen.Add(variable))
                    {
                        variables.Add(variable);
                    }
                    break;
                case Compound compound:
                    var arguments = compound.ArgumentSpan;
                    for (var i = arguments.Length - 1; i >= 0; i--)
                    {
                        pending.Push(arguments[i]);
                    }
                    break;
            }
        }
        return variables;
    }

    public static bool ContainsVariable(Term term)
    {
        var pending = new Stack<Term>();
        pending.Push(term);
        while (pending.TryPop(out var current))
        {
            switch (current)
            {
                case Var:
                    return true;
                case Compound compound:
                    foreach (var argument in compound.ArgumentSpan)
                    {
                        pending.Push(argument);
                    }
                    break;
            }
        }
        return false;
    }

    // "resolve" follows bindings at each node; "mapVar" gives the final term for an unbound variable.
    // A cyclic term, made by X = f(X), throws type_error(acyclic_term) instead of looping forever.
    public static Term Map(Term term, Func<Term, Term> resolve, Func<Var, Term> mapVar)
        => Map(term, resolve, mapVar, new Expanding(keepCycles: false));

    // Like Map, but a cyclic term ends in the variable that it goes back to, so the value of X after X = f(X) is f(X).
    public static Term MapWithCycles(Term term, Func<Term, Term> resolve, Func<Var, Term> mapVar)
        => Map(term, resolve, mapVar, new Expanding(keepCycles: true));

    // The bound variables on the way from the top to the term being mapped. Meeting one again means that the term is cyclic.
    private sealed class Expanding(bool keepCycles)
    {
        private readonly HashSet<Var> variables = new(ReferenceEqualityComparer.Instance);

        // False when the variable is met again and is to be left as it is.
        public bool Enter(Var variable) => this.variables.Add(variable) || (keepCycles ? false : throw PrologErrors.TypeError("acyclic_term", variable));

        public void Leave(Var variable) => this.variables.Remove(variable);
    }

    private static Term Map(Term term, Func<Term, Term> resolve, Func<Var, Term> mapVar, Expanding expanding)
    {
        if (term is not Var variable)
        {
            return MapResolved(term, resolve, mapVar, expanding);
        }
        var value = resolve(variable);
        if (value is Var unbound)
        {
            return mapVar(unbound);
        }
        if (!expanding.Enter(variable))
        {
            return mapVar(variable);
        }
        try
        {
            return MapResolved(value, resolve, mapVar, expanding);
        }
        finally
        {
            expanding.Leave(variable);
        }
    }

    private static Term MapResolved(Term term, Func<Term, Term> resolve, Func<Var, Term> mapVar, Expanding expanding)
    {
        if (term is Compound && !DeepRecursion.HasRoom())
        {
            return DeepRecursion.Continue((term, resolve, mapVar, expanding), static state => MapResolved(state.term, state.resolve, state.mapVar, state.expanding));
        }
        switch (term)
        {
            case Compound { IsListCell: true } cell:
                return MapList(cell, resolve, mapVar, expanding);
            case Compound compound:
                // Terms are immutable, so a compound whose arguments all map to themselves is kept as it is.
                var source = compound.ArgumentSpan;
                Term[]? arguments = null;
                for (var i = 0; i < source.Length; i++)
                {
                    var mapped = Map(source[i], resolve, mapVar, expanding);
                    if (arguments is null && !ReferenceEquals(mapped, source[i]))
                    {
                        arguments = new Term[source.Length];
                        source[..i].CopyTo(arguments);
                    }
                    if (arguments is not null)
                    {
                        arguments[i] = mapped;
                    }
                }
                return arguments is null ? compound : Compound.CreateOwned(compound.Name, arguments);
            default:
                return term;
        }
    }

    private static Term MapList(Compound cell, Func<Term, Term> resolve, Func<Var, Term> mapVar, Expanding expanding)
    {
        var cells = new List<Compound>();
        var items = new List<Term>();
        var tailVariables = new List<Var>();
        try
        {
            Term current = cell;
            while (current is Compound { IsListCell: true } next)
            {
                cells.Add(next);
                items.Add(Map(next.ArgumentSpan[0], resolve, mapVar, expanding));
                current = next.ArgumentSpan[1];
                if (current is Var tailVariable && resolve(tailVariable) is not Var)
                {
                    if (!expanding.Enter(tailVariable))
                    {
                        break;
                    }
                    tailVariables.Add(tailVariable);
                    current = resolve(tailVariable);
                }
            }
            // From the end, a cell whose element and rest are unchanged is kept, so an unchanged suffix is shared.
            // A rest reached through a bound variable is never the same object, so that cell is rebuilt.
            var list = Map(current, resolve, mapVar, expanding);
            for (var i = items.Count - 1; i >= 0; i--)
            {
                var original = cells[i].ArgumentSpan;
                list = ReferenceEquals(items[i], original[0]) && ReferenceEquals(list, original[1])
                    ? cells[i]
                    : Compound.CreateOwned(Compound.ListCellName, [items[i], list]);
            }
            return list;
        }
        finally
        {
            foreach (var tailVariable in tailVariables)
            {
                expanding.Leave(tailVariable);
            }
        }
    }
}
