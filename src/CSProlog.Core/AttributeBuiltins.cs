namespace CSProlog;

/// <summary>
/// Attributes of variables: data that a program puts on an unbound variable, and a hook that is asked when the variable is bound.
/// <c>freeze/2</c>, <c>dif/2</c> and <c>when/2</c>, which are in the library written in Prolog, stand on them.
/// </summary>
internal static class AttributeBuiltins
{
    private const string LibraryHook = PredicateIndicator.LibraryPrefix + "attr_hook_";

    public static void Register(PrologEngine engine)
    {
        void Deterministic(string name, int arity, DeterministicPredicate predicate) => engine.DefineDeterministicPredicate(name, arity, predicate, library: true);

        Deterministic("attvar", 1, static (context, arguments) => context.Resolve(arguments[0]) is Var { Attributes: not null });
        Deterministic("put_attr", 3, static (context, arguments) =>
        {
            var variable = context.Resolve(arguments[0]) as Var ?? throw UninstantiationError(context.ResolveDeep(arguments[0]));
            context.Bindings.SetAttribute(variable, RequireModule(context, arguments[1]), arguments[2]);
            return true;
        });
        Deterministic("get_attr", 3, static (context, arguments)
            => context.Resolve(arguments[0]) is Var variable && Attribute.Find(variable.Attributes, RequireModule(context, arguments[1])) is { } value && context.Unify(arguments[2], value));
        Deterministic("del_attr", 2, static (context, arguments) =>
        {
            var module = RequireModule(context, arguments[1]);
            if (context.Resolve(arguments[0]) is Var variable && Attribute.Find(variable.Attributes, module) is not null)
            {
                context.Bindings.SetAttribute(variable, module, null);
            }
            return true;
        });
        Deterministic("term_attvars", 2, static (context, arguments)
            => context.Unify(arguments[1], ListShape.Build(Attributed(context, [arguments[0]]))));
        Deterministic("copy_term_nat", 2, static (context, arguments) => context.Unify(context.CopyResolved(arguments[0]), arguments[1]));
        Deterministic("copy_term", 3, static (context, arguments) =>
        {
            var residue = ListShape.Build(Residue(context, [arguments[0]]));
            var copy = (Compound)context.CopyResolved(new Compound("copy", arguments[0], residue));
            return context.Unify(arguments[1], copy.ArgumentSpan[0]) && context.Unify(arguments[2], copy.ArgumentSpan[1]);
        });
        Deterministic("frozen", 2, static (context, arguments)
            => context.Unify(arguments[1], Residue(context, [arguments[0]]) is [.. var rest, var last] ? Enumerable.Reverse(rest).Aggregate(last, static (goals, goal) => new Compound(",", goal, goals)) : new Atom("true")));
        Deterministic("unifiable", 3, static (context, arguments)
            => context.Bindings.FindUnifier(arguments[0], arguments[1]) is { } unifier && context.Unify(arguments[2], ListShape.Build(unifier)));
        Deterministic("same_term", 2, static (context, arguments) => ReferenceEquals(context.Resolve(arguments[0]), context.Resolve(arguments[1])));
    }

    // The goal that asks an attribute when its variable was bound: attr_unify_hook(Value, Other) of its module.
    public static Term HookOf(PrologEngine engine, string module, Term value, Term other)
        => module is "freeze" or "dif" or "when" && engine.TryGetPredicate(new(LibraryHook, 3), out _)
            ? new Compound(LibraryHook, new Atom(module), value, other)
            : new Compound(PredicateIndicator.ModuleName(module, "attr_unify_hook"), value, other);

    // The goals that would put the same attributes on the variables in the terms, and on those that these lead to.
    public static List<Term> Residue(PredicateContext context, IEnumerable<Term> terms)
    {
        var goals = new List<Term>();
        var said = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        foreach (var variable in Attributed(context, terms))
        {
            for (var attribute = variable.Attributes; attribute is not null; attribute = attribute.Next)
            {
                switch (attribute.Module)
                {
                    case "freeze":
                        goals.Add(new Compound("freeze", variable, attribute.Value));
                        break;
                    case "dif" or "when":
                        // A list of what waits for this variable. The same can wait for others too, and can have been settled by one of them.
                        foreach (var item in Enumerable.Reverse(ListShape.Of(context, attribute.Value).Items))
                        {
                            if (context.Resolve(item) is Compound waiting && said.Add(waiting) && Waiting(context, waiting) is { } goal)
                            {
                                goals.Add(goal);
                            }
                        }
                        break;
                    default:
                        goals.Add(new Compound("put_attr", variable, new Atom(attribute.Module), attribute.Value));
                        break;
                }
            }
        }
        return goals;
    }

    // dif(X, Y), or when(Condition, Goal, Done) as long as it is not done.
    private static Term? Waiting(PredicateContext context, Compound waiting) => waiting.ArgumentSpan.Length == 2
        ? context.IsUnifiable(waiting.ArgumentSpan[0], waiting.ArgumentSpan[1]) ? waiting : null
        : context.Resolve(waiting.ArgumentSpan[2]) is Var ? new Compound("when", waiting.ArgumentSpan[0], waiting.ArgumentSpan[1]) : null;

    private static List<Var> Attributed(PredicateContext context, IEnumerable<Term> terms)
    {
        var found = new List<Var>();
        var seen = new HashSet<Var>(ReferenceEqualityComparer.Instance);
        var pending = new Queue<Term>(terms);
        while (pending.TryDequeue(out var term))
        {
            foreach (var variable in TermWalker.CollectVariables(TermWalker.MapWithCycles(term, Bindings.Resolve, static variable => variable)))
            {
                if (variable is { Value: null, Attributes: not null } && seen.Add(variable))
                {
                    found.Add(variable);
                    for (var attribute = variable.Attributes; attribute is not null; attribute = attribute.Next)
                    {
                        pending.Enqueue(attribute.Value);
                    }
                }
            }
        }
        return found;
    }

    private static string RequireModule(PredicateContext context, Term term) => context.Resolve(term) switch
    {
        Atom atom => atom.Name,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw PrologErrors.TypeError("atom", context.ResolveDeep(other)),
    };

    private static PrologException UninstantiationError(Term culprit) => new(new Compound("error", new Compound("uninstantiation_error", culprit), new Var("_"))) { IsOfTheEngine = true };
}
