namespace CSProlog;

/// <summary>
/// Builtin predicates that read and change the clause database.
/// </summary>
internal static class DatabaseBuiltins
{
    public static void Register(PrologEngine engine)
    {
        engine.DefineDeterministicPredicate("assertz", 1, static (context, arguments) => Assert(context, arguments[0], atEnd: true));
        engine.DefineDeterministicPredicate("assert", 1, static (context, arguments) => Assert(context, arguments[0], atEnd: true));
        engine.DefineDeterministicPredicate("asserta", 1, static (context, arguments) => Assert(context, arguments[0], atEnd: false));
        engine.DefineNondeterministicPredicate("retract", 1, Retract);
        engine.DefineDeterministicPredicate("retractall", 1, RetractAll);
        engine.DefineDeterministicPredicate("abolish", 1, Abolish);
        engine.DefineNondeterministicPredicate("clause", 2, Clause);
        engine.DefineNondeterministicPredicate("current_predicate", 1, CurrentPredicate);
        engine.DefineDeterministicPredicate("dynamic", 1, Dynamic);

        // Clauses may come from anywhere already. The declaration makes the predicate exist before it has any.
        engine.DefineDeterministicPredicate("multifile", 1, Dynamic, library: true);
    }

    private static bool Assert(PredicateContext context, Term clause, bool atEnd)
    {
        context.Engine.AddClause(context.CopyResolved(clause), atEnd, isDynamic: true);
        return true;
    }

    private static IEnumerable<bool> Retract(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var (head, body, _) = PrologEngine.SplitClause(arguments[0]);
        var indicator = PredicateIndicator.Of(head);
        if (!context.Engine.TryGetPredicate(indicator, out var entry))
        {
            yield break;
        }
        if (entry is not UserPredicate predicate)
        {
            throw PrologErrors.PermissionError("modify", "static_procedure", indicator.ToTerm());
        }
        foreach (var (clause, isLast) in WithLast(predicate.Clauses.Candidates(head as Compound)))
        {
            // A clause that something else removed in the meantime is not there to retract any more.
            if (clause.IsRemoved)
            {
                continue;
            }
            var (clauseHead, clauseBody) = clause.Rename(context.Bindings);
            var matched = context.Unify(head, clauseHead) && context.Unify(body, clauseBody);
            if (matched)
            {
                context.Engine.RemoveClause(predicate, clause);
            }
            yield return isLast ? context.Last(matched) : matched;
        }
    }

    private static bool RetractAll(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var head = context.Resolve(arguments[0]);
        if (head is Var)
        {
            throw PrologErrors.InstantiationError();
        }
        if (head is not (Atom or Compound))
        {
            throw PrologErrors.TypeError("callable", head);
        }
        var indicator = PredicateIndicator.Of(head);
        if (!context.Engine.TryGetPredicate(indicator, out var entry))
        {
            // As in ISO Prolog, an unknown predicate becomes dynamic, so that a later call fails instead of throwing.
            context.Engine.DeclareDynamic(indicator);
            return true;
        }
        if (entry is not UserPredicate predicate)
        {
            throw PrologErrors.PermissionError("modify", "static_procedure", indicator.ToTerm());
        }
        foreach (var clause in predicate.Clauses.Candidates(head as Compound).All())
        {
            if (context.IsUnifiable(head, clause.Rename(context.Bindings).Head))
            {
                context.Engine.RemoveClause(predicate, clause);
            }
        }
        return true;
    }

    private static bool Abolish(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var indicator = RequirePredicateIndicator(context, arguments[0]);
        if (context.Engine.TryGetPredicate(indicator, out var entry) && entry is not UserPredicate)
        {
            throw PrologErrors.PermissionError("modify", "static_procedure", indicator.ToTerm());
        }
        context.Engine.RemovePredicate(indicator);
        return true;
    }

    private static IEnumerable<bool> Clause(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var head = context.Resolve(arguments[0]);
        if (head is Var)
        {
            throw PrologErrors.InstantiationError();
        }
        if (head is not (Atom or Compound))
        {
            throw PrologErrors.TypeError("callable", head);
        }
        var body = context.Resolve(arguments[1]);
        if (body is not (Var or Atom or Compound))
        {
            throw PrologErrors.TypeError("callable", body);
        }
        var indicator = PredicateIndicator.Of(head);
        if (!context.Engine.TryGetPredicate(indicator, out var entry))
        {
            yield break;
        }
        if (entry is not UserPredicate predicate)
        {
            throw PrologErrors.PermissionError("access", "private_procedure", indicator.ToTerm());
        }
        context.TableUses?.Add(predicate.Clauses);
        foreach (var (clause, isLast) in WithLast(predicate.Clauses.Candidates(head as Compound)))
        {
            var (clauseHead, clauseBody) = clause.Rename(context.Bindings);
            var matched = context.Unify(head, clauseHead) && context.Unify(body, clauseBody);
            yield return isLast ? context.Last(matched) : matched;
        }
    }

    // Each clause with whether it is the last one, after which nothing is left to come back for.
    private static IEnumerable<(Clause Clause, bool IsLast)> WithLast(ClauseRange clauses)
    {
        var next = clauses.Start;
        var clause = clauses.Next(ref next);
        while (clause is not null)
        {
            var following = clauses.Next(ref next);
            yield return (clause, following is null);
            clause = following;
        }
    }

    private static IEnumerable<bool> CurrentPredicate(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var pattern = context.Resolve(arguments[0]);
        if (pattern is not (Var or Compound { Name: "/", ArgumentSpan.Length: 2 }))
        {
            throw PrologErrors.TypeError("predicate_indicator", context.ResolveDeep(pattern));
        }
        foreach (var (indicator, entry) in context.Engine.GetPredicates())
        {
            // A predicate made by dynamic/1, or whose clauses were all retracted, still exists.
            if (entry is UserPredicate)
            {
                yield return context.Unify(pattern, indicator.ToTerm());
            }
        }
    }

    private static bool Dynamic(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        foreach (var indicator in Declared(context, arguments[0]))
        {
            context.Engine.DeclareDynamic(RequirePredicateIndicator(context, indicator));
        }
        return true;
    }

    // The items of a declaration, which can be one item, a conjunction of them, or a list of them, such as dynamic((p/1, q/2)).
    internal static IEnumerable<Term> Declared(PredicateContext context, Term declared)
    {
        var pending = new Stack<Term>();
        pending.Push(declared);
        while (pending.TryPop(out var item))
        {
            switch (context.Resolve(item))
            {
                case Compound { Name: ",", ArgumentSpan.Length: 2 } conjunction:
                    pending.Push(conjunction.ArgumentSpan[1]);
                    pending.Push(conjunction.ArgumentSpan[0]);
                    break;
                case Compound { IsListCell: true } cell:
                    pending.Push(cell.ArgumentSpan[1]);
                    pending.Push(cell.ArgumentSpan[0]);
                    break;
                case Atom { Name: Atom.EmptyListName }:
                    break;
                case var one:
                    yield return one;
                    break;
            }
        }
    }

    internal static PredicateIndicator RequirePredicateIndicator(PredicateContext context, Term term)
    {
        var resolved = context.Resolve(term);
        if (resolved is Var)
        {
            throw PrologErrors.InstantiationError();
        }
        if (resolved is not Compound { Name: "/", ArgumentSpan.Length: 2 } indicator)
        {
            throw PrologErrors.TypeError("predicate_indicator", context.ResolveDeep(resolved));
        }
        var name = context.Resolve(indicator.ArgumentSpan[0]);
        if (name is Var)
        {
            throw PrologErrors.InstantiationError();
        }
        if (name is not Atom atom)
        {
            throw PrologErrors.TypeError("atom", context.ResolveDeep(name));
        }
        return new(atom.Name, TermBuiltins.RequireNonNegativeInteger(context, indicator.ArgumentSpan[1]));
    }
}
