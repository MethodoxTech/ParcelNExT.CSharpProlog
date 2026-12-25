using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// Builtin predicates beyond ISO Prolog that programs written for SWI-Prolog expect: for terms, lists, numbers, and state that outlives backtracking.
/// All are library predicates, so a program that has its own version of one replaces it.
/// </summary>
internal static class EverydayBuiltins
{
    // The predicates of the Prolog text library that need to keep something while they are backtracked into, such as limit/2, hold it here.
    private static readonly ConditionalWeakTable<Term, StrongBox<BigInteger>> counters = [];
    private static readonly ConditionalWeakTable<Term, HashSet<string>> seen = [];

    public static void Register(PrologEngine engine)
    {
        engine.AddState(new EverydayState());

        void Deterministic(string name, int arity, DeterministicPredicate predicate) => engine.DefineDeterministicPredicate(name, arity, predicate, library: true);
        void Nondeterministic(string name, int arity, NondeterministicPredicate predicate) => engine.DefineNondeterministicPredicate(name, arity, predicate, library: true);

        // Terms
        Deterministic("subsumes_term", 2, static (context, arguments) => Subsumes(context, arguments[0], arguments[1]));
        Deterministic("=@=", 2, static (context, arguments) => IsVariant(context, arguments[0], arguments[1]));
        Deterministic("\\=@=", 2, static (context, arguments) => !IsVariant(context, arguments[0], arguments[1]));
        Deterministic("?=", 2, static (context, arguments) => context.Compare(arguments[0], arguments[1]) == 0 || !context.IsUnifiable(arguments[0], arguments[1]));
        Deterministic("numbervars", 3, NumberVars);
        Deterministic("numbervars", 1, static (context, arguments) => NumberVars(context, [arguments[0], new Integer(0), new Var("_")]));
        Deterministic("compound_name_arity", 3, static (context, arguments) => CompoundName(context, arguments, asList: false));
        Deterministic("compound_name_arguments", 3, static (context, arguments) => CompoundName(context, arguments, asList: true));
        Deterministic("acyclic_term", 1, static (context, arguments) => IsAcyclic(context, arguments[0]));
        Deterministic("cyclic_term", 1, static (context, arguments) => !IsAcyclic(context, arguments[0]));
        Deterministic("nonground", 2, static (context, arguments)
            => TermWalker.CollectVariables(context.ResolveDeep(arguments[0])) is [var first, ..] && context.Unify(arguments[1], first));

        // Numbers
        Deterministic("succ", 2, Succ);
        Deterministic("plus", 3, Plus);
        Deterministic("divmod", 4, static (context, arguments) =>
        {
            var (dividend, divisor) = (Arithmetic.EvaluateInteger(context, arguments[0]), Arithmetic.EvaluateInteger(context, arguments[1]));
            return context.Unify(arguments[2], new Integer(Arithmetic.FloorDivide(dividend, divisor))) && context.Unify(arguments[3], new Integer(Arithmetic.Modulo(dividend, divisor)));
        });
        Deterministic("nth_integer_root_and_remainder", 4, static (context, arguments) =>
        {
            var number = Arithmetic.EvaluateInteger(context, arguments[1]);
            var degree = Arithmetic.EvaluateInteger(context, arguments[0]);
            var root = Arithmetic.IntegerRoot(number, degree);
            return context.Unify(arguments[2], new Integer(root)) && context.Unify(arguments[3], new Integer(number - BigInteger.Pow(root, (int)BigInteger.Min(degree, int.MaxValue))));
        });
        Deterministic("random_between", 3, static (context, arguments) =>
        {
            var (low, high) = (Arithmetic.EvaluateInteger(context, arguments[0]), Arithmetic.EvaluateInteger(context, arguments[1]));
            return low <= high && context.Unify(arguments[2], new Integer(low + Arithmetic.RandomBelow(context, high - low + 1)));
        });
        Deterministic("random", 1, static (context, arguments) => context.Unify(arguments[0], new Float(Arithmetic.RandomFloat(context))));
        Deterministic("random_member", 2, static (context, arguments) => ListShape.RequireProper(context, arguments[1]) is { Count: > 0 } items
            && context.Unify(arguments[0], items[(int)Arithmetic.RandomBelow(context, items.Count)]));
        Deterministic("random_permutation", 2, static (context, arguments) =>
        {
            var items = ListShape.RequireProper(context, arguments[0]).ToArray();
            for (var i = items.Length - 1; i > 0; i--)
            {
                var j = (int)Arithmetic.RandomBelow(context, i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
            return context.Unify(arguments[1], ListShape.Build(items));
        });
        Deterministic("set_random", 1, static (context, arguments) =>
        {
            if (context.Resolve(arguments[0]) is Compound { Name: "seed", ArgumentSpan.Length: 1 } seed)
            {
                context.Engine.Touch();
                context.GetState<EverydayState>().Random = context.Resolve(seed.ArgumentSpan[0]) is Atom { Name: "random" }
                    ? new Random()
                    : new Random((int)(Arithmetic.EvaluateInteger(context, seed.ArgumentSpan[0]) & int.MaxValue));
                return true;
            }
            throw PrologErrors.DomainError("set_random_option", context.ResolveDeep(arguments[0]));
        });
        Deterministic("arithmetic_function", 1, ArithmeticFunction);

        // Lists
        Deterministic("sort", 4, SortByKey);
        Deterministic("sum_list", 2, SumList);
        Deterministic("sumlist", 2, SumList);
        Deterministic("max_list", 2, static (context, arguments) => Extreme(context, arguments, 1));
        Deterministic("min_list", 2, static (context, arguments) => Extreme(context, arguments, -1));
        Deterministic("$best_first", 3, BestFirst);
        Deterministic("numlist", 3, static (context, arguments) =>
        {
            var (low, high) = (RequireInteger(context, arguments[0]), RequireInteger(context, arguments[1]));
            return low <= high && context.Unify(arguments[2], ListShape.Build(Enumerable.Range(0, checked((int)(high - low + 1))).Select(i => (Term)new Integer(low + i))));
        });
        Deterministic("list_to_set", 2, ListToSet);
        Deterministic("list_to_ord_set", 2, static (context, arguments)
            => context.Unify(arguments[1], ListShape.Build(TermSorting.Sort(context, ListShape.RequireProper(context, arguments[0]), unique: true))));
        Deterministic("flatten", 2, Flatten);

        // State
        Deterministic("b_setval", 2, static (context, arguments) =>
        {
            context.SetGlobal(RequireKey(context, arguments[0]), arguments[1]);
            return true;
        });
        Deterministic("nb_setval", 2, static (context, arguments) =>
        {
            context.KeepGlobal(RequireKey(context, arguments[0]), arguments[1]);
            return true;
        });
        Deterministic("b_getval", 2, GetGlobal);
        Deterministic("nb_getval", 2, GetGlobal);
        Deterministic("flag", 3, static (context, arguments) =>
        {
            var flags = context.GetState<EverydayState>().Flags;
            var key = RequireKey(context, arguments[0]);
            if (!context.Unify(arguments[1], flags.TryGetValue(key, out var old) ? old : new Integer(0)))
            {
                return false;
            }
            flags[key] = Arithmetic.Evaluate(context, arguments[2]).ToTerm();
            context.Engine.Touch();
            return true;
        });
        Deterministic("gensym", 2, static (context, arguments) =>
        {
            var symbols = context.GetState<EverydayState>().Symbols;
            var stem = RequireKey(context, arguments[0]);
            var number = symbols[stem] = symbols.GetValueOrDefault(stem) + 1;
            context.Engine.Touch();
            return context.Unify(arguments[1], new Atom(stem + number.ToString(CultureInfo.InvariantCulture)));
        });
        Deterministic("reset_gensym", 1, static (context, arguments) =>
        {
            context.GetState<EverydayState>().Symbols.Remove(RequireKey(context, arguments[0]));
            context.Engine.Touch();
            return true;
        });
        Deterministic("reset_gensym", 0, static (context, _) =>
        {
            context.GetState<EverydayState>().Symbols.Clear();
            context.Engine.Touch();
            return true;
        });
        Deterministic("$counter", 1, static (context, arguments) =>
        {
            // Each counter is a term object of its own, and its entry in the table goes when the term does.
            var counter = new Compound("$counter", new Atom("counter"));
            counters.Add(counter, new(BigInteger.Zero));
            return context.Unify(arguments[0], counter);
        });
        Deterministic("$count", 2, static (context, arguments) => context.Unify(arguments[1], new Integer(++CounterOf(context, arguments[0]).Value)));
        Deterministic("$counted", 2, static (context, arguments) => context.Unify(arguments[1], new Integer(CounterOf(context, arguments[0]).Value)));
        Deterministic("$first_time", 2, static (context, arguments)
            => seen.GetOrCreateValue(context.Resolve(arguments[0])).Add(TermSorting.VariantKey(context, context.ResolveDeep(arguments[1]))));

        // The program and the time
        Nondeterministic("predicate_property", 2, PredicateProperty);
        Nondeterministic("current_predicate", 2, CurrentPredicate);
        Deterministic("statistics", 2, Statistics);
        Deterministic("get_time", 1, static (context, arguments)
            => context.Unify(arguments[0], new Float((DateTime.UtcNow - DateTime.UnixEpoch).TotalSeconds)));
        for (var arity = 2; arity <= Machine.MaxCallArity + 1; arity++)
        {
            engine.DefineExpandingPredicate(">>", arity, CallLambda, library: true);
            engine.DefineExpandingPredicate("/", arity, static (context, arguments) => CallCopy(context, arguments[0], null, arguments[1], [.. arguments.Skip(2)]), library: true);
        }
    }

    // True when a substitution for the variables of "general" alone makes it "specific". Leaves no bindings behind.
    private static bool Subsumes(PredicateContext context, Term general, Term specific)
    {
        var fixedTerm = context.ResolveDeep(specific);
        var variables = new Compound("v", [.. TermWalker.CollectVariables(fixedTerm), new Atom("end")]);

        // The variables of the specific term become constants first, so that unification cannot touch them.
        var constants = variables.ArgumentSpan[..^1].ToArray().Select((variable, i) => (Variable: (Var)variable, Constant: (Term)new Compound("$fixed", new Integer(i))))
            .ToDictionary(pair => pair.Variable, pair => pair.Constant, (IEqualityComparer<Var>)ReferenceEqualityComparer.Instance);
        Term Freeze(Term term) => TermWalker.Map(term, static other => other, variable => constants.GetValueOrDefault(variable, variable));
        return context.IsUnifiable(context.ResolveDeep(general) is var pattern && TermWalker.CollectVariables(pattern).Exists(constants.ContainsKey) ? Freeze(pattern) : pattern, Freeze(fixedTerm));
    }

    private static bool IsVariant(PredicateContext context, Term left, Term right)
        => TermSorting.VariantKey(context, context.ResolveDeep(left)) == TermSorting.VariantKey(context, context.ResolveDeep(right));

    private static bool IsAcyclic(PredicateContext context, Term term)
    {
        try
        {
            context.ResolveDeep(term);
            return true;
        }
        catch (PrologException exception) when (exception.ErrorTerm is Compound { Name: "error" } error && error.ArgumentSpan[0] is Compound { Name: "type_error" })
        {
            return false;
        }
    }

    private static bool NumberVars(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var number = RequireInteger(context, arguments[1]);
        foreach (var variable in TermWalker.CollectVariables(context.ResolveDeep(arguments[0])))
        {
            if (!context.Unify(variable, new Compound("$VAR", new Integer(number))))
            {
                return false;
            }
            number++;
        }
        return context.Unify(arguments[2], new Integer(number));
    }

    private static bool CompoundName(PredicateContext context, IReadOnlyList<Term> arguments, bool asList)
    {
        switch (context.Resolve(arguments[0]))
        {
            case Compound compound:
                return context.Unify(arguments[1], new Atom(compound.Name))
                    && context.Unify(arguments[2], asList ? ListShape.Build(compound.ArgumentSpan.ToArray()) : new Integer(compound.ArgumentSpan.Length));
            case Var:
                break;
            case var other:
                throw PrologErrors.TypeError("compound", other);
        }
        var name = context.Resolve(arguments[1]) switch
        {
            Atom atom => atom.Name,
            Var => throw PrologErrors.InstantiationError(),
            var other => throw PrologErrors.TypeError("atom", context.ResolveDeep(other)),
        };
        var parts = asList
            ? ListShape.RequireProper(context, arguments[2]).ToArray()
            : [.. Enumerable.Range(0, TermBuiltins.RequireNonNegativeInteger(context, arguments[2])).Select(_ => (Term)context.NewVariable())];

        // SWI-Prolog has compounds without arguments, foo(), and this engine does not.
        return parts.Length == 0 ? throw PrologErrors.DomainError("compound_with_arguments", new Atom(name)) : context.Unify(arguments[0], new Compound(name, parts));
    }

    private static bool Succ(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var (low, high) = (context.Resolve(arguments[0]), context.Resolve(arguments[1]));
        if (low is not Var)
        {
            var next = TermBuiltins.RequireNonNegative(context, low) + 1;
            if (high is not Var)
            {
                TermBuiltins.RequireNonNegative(context, high);
            }
            return context.Unify(high, new Integer(next));
        }
        var value = TermBuiltins.RequireNonNegative(context, high);
        return !value.IsZero && context.Unify(low, new Integer(value - 1));
    }

    private static bool Plus(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        if (context.Resolve(arguments[2]) is Var)
        {
            return context.Unify(arguments[2], new Integer(RequireInteger(context, arguments[0]) + RequireInteger(context, arguments[1])));
        }
        var sum = RequireInteger(context, arguments[2]);
        return context.Resolve(arguments[0]) is Var
            ? context.Unify(arguments[0], new Integer(sum - RequireInteger(context, arguments[1])))
            : context.Unify(arguments[1], new Integer(sum - RequireInteger(context, arguments[0])));
    }

    // :- arithmetic_function(double/1) lets double(4) stand in an expression, worked out by double/2.
    private static bool ArithmeticFunction(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        if (context.Resolve(arguments[0]) is not Compound { Name: "/", ArgumentSpan.Length: 2 } indicator
            || context.Resolve(indicator.ArgumentSpan[0]) is not Atom name || context.Resolve(indicator.ArgumentSpan[1]) is not Integer arity)
        {
            throw PrologErrors.TypeError("predicate_indicator", context.ResolveDeep(arguments[0]));
        }
        context.Engine.Touch();
        context.GetState<EverydayState>().ArithmeticFunctions.Add(new(name.Name, (int)arity.Value));
        return true;
    }

    // sort(Key, Order, List, Sorted). A Key of 0 is the whole term. The sort is stable, and @< and @> keep the first of the terms whose keys are the same.
    private static bool SortByKey(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var key = TermBuiltins.RequireNonNegativeInteger(context, arguments[0]);
        var order = context.Resolve(arguments[1]) switch
        {
            Atom { Name: "@<" or "@=<" or "@>" or "@>=" } atom => atom.Name,
            Var => throw PrologErrors.InstantiationError(),
            var other => throw PrologErrors.DomainError("order", context.ResolveDeep(other)),
        };
        var items = ListShape.RequireProper(context, arguments[2]).Select(item => (Key: KeyOf(item), Item: item)).ToList();
        var comparer = Comparer<Term>.Create(order[1] == '<' || order == "@=<" ? context.Compare : (x, y) => context.Compare(y, x));
        var sorted = items.OrderBy(pair => pair.Key, comparer).ToList();
        if (order is "@<" or "@>")
        {
            var kept = new List<(Term Key, Term Item)>(sorted.Count);
            foreach (var pair in sorted)
            {
                if (kept.Count == 0 || context.Compare(kept[^1].Key, pair.Key) != 0)
                {
                    kept.Add(pair);
                }
            }
            sorted = kept;
        }
        return context.Unify(arguments[3], ListShape.Build(sorted.Select(static pair => pair.Item)));

        Term KeyOf(Term item) => key == 0 ? item : context.Resolve(item) switch
        {
            Compound compound when compound.ArgumentSpan.Length >= key => compound.ArgumentSpan[key - 1],
            Var => throw PrologErrors.InstantiationError(),
            var other => throw PrologErrors.TypeError("compound", context.ResolveDeep(other)),
        };
    }

    private static bool SumList(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var sum = Number.Of(BigInteger.Zero);
        foreach (var item in ListShape.RequireProper(context, arguments[0]))
        {
            sum = Arithmetic.Add(sum, Arithmetic.Evaluate(context, item));
        }
        return context.Unify(arguments[1], sum.ToTerm());
    }

    // Fails for an empty list. A sign of 1 gives the largest number, and -1 the smallest.
    private static bool Extreme(PredicateContext context, IReadOnlyList<Term> arguments, int sign)
    {
        Number? best = null;
        foreach (var item in ListShape.RequireProper(context, arguments[0]))
        {
            var number = Arithmetic.Evaluate(context, item);
            if (best is not { } so_far || Number.Compare(number, so_far) * sign > 0)
            {
                best = number;
            }
        }
        return best is { } found && context.Unify(arguments[1], found.ToTerm());
    }

    // '$best_first'(Which, Keys, Index-Key) is for aggregate_all(max(X), ...) and its like: the position of the first best key, and the key.
    // Expressions are worked out. Numbers compare by value, and other terms in the standard order.
    private static bool BestFirst(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var sign = context.Resolve(arguments[0]) is Atom { Name: "max" } ? 1 : -1;
        (int Index, Term Key)? best = null;
        var index = 0;
        foreach (var item in ListShape.RequireProper(context, arguments[1]))
        {
            var key = context.ResolveDeep(item);
            if (key is Compound)
            {
                try
                {
                    key = Arithmetic.Evaluate(context, key).ToTerm();
                }
                catch (PrologException)
                {
                    // Not an expression, so it is compared as the term it is.
                }
            }
            if (best is not { } so_far || Compare(key, so_far.Key) * sign > 0)
            {
                best = (index, key);
            }
            index++;
        }
        return best is { } found && context.Unify(arguments[2], new Compound("-", new Integer(found.Index), found.Key));

        int Compare(Term x, Term y) => x is Integer or Rational or Float && y is Integer or Rational or Float ? Number.Compare(Number.Of(x), Number.Of(y)) : context.Compare(x, y);
    }

    // Keeps the first of the elements that are ==.
    private static bool ListToSet(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var items = ListShape.RequireProper(context, arguments[0]);
        var kept = new bool[items.Count];
        Term? previous = null;
        foreach (var i in Enumerable.Range(0, items.Count).OrderBy(i => items[i], Comparer<Term>.Create(context.Compare)))
        {
            kept[i] = previous is null || context.Compare(previous, items[i]) != 0;
            previous = items[i];
        }
        return context.Unify(arguments[1], ListShape.Build(items.Where((_, i) => kept[i])));
    }

    private static bool Flatten(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var items = new List<Term>();
        var pending = new Stack<Term>([arguments[0]]);
        while (pending.TryPop(out var term))
        {
            switch (context.Resolve(term))
            {
                case Compound { IsListCell: true } cell:
                    pending.Push(cell.ArgumentSpan[1]);
                    pending.Push(cell.ArgumentSpan[0]);
                    break;
                case Atom { Name: Atom.EmptyListName }:
                    break;
                case var item:
                    items.Add(item);
                    break;
            }
            context.CancellationToken.ThrowIfCancellationRequested();
        }
        return context.Unify(arguments[1], ListShape.Build(items));
    }

    private static bool GetGlobal(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var key = RequireKey(context, arguments[0]);
        var value = context.GetGlobal(key) ?? throw new PrologException(new Compound("error", new Compound("existence_error", new Atom("variable"), new Atom(key)), new Var("_"))) { IsOfTheEngine = true };
        return context.Unify(arguments[1], value);
    }

    private static StrongBox<BigInteger> CounterOf(PredicateContext context, Term term)
        => counters.TryGetValue(context.Resolve(term), out var counter) ? counter : throw PrologErrors.TypeError("counter", context.ResolveDeep(term));

    private static IEnumerable<bool> CurrentPredicate(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        foreach (var (indicator, entry) in context.Engine.GetPredicates())
        {
            if (entry is UserPredicate { Clauses.IsEmpty: false })
            {
                yield return context.Unify(arguments[0], new Atom(indicator.Name)) && context.Unify(arguments[1], HeadOf(indicator));
            }
        }
    }

    private static Term HeadOf(PredicateIndicator indicator)
        => indicator.Arity == 0 ? new Atom(indicator.Name) : new Compound(indicator.Name, [.. Enumerable.Range(0, indicator.Arity).Select(_ => (Term)new Var("_"))]);

    private static IEnumerable<bool> PredicateProperty(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var head = context.Resolve(arguments[0]);
        var predicates = head switch
        {
            Var => context.Engine.GetPredicates().Where(static pair => !pair.Key.Name.StartsWith('$')).ToList(),
            Atom or Compound => context.Engine.TryGetPredicate(PredicateIndicator.Of(head), out var found) ? [new(PredicateIndicator.Of(head), found)] : [],
            _ => throw PrologErrors.TypeError("callable", head),
        };
        foreach (var (indicator, entry) in predicates)
        {
            var properties = new List<Term> { new Atom("defined"), new Atom("visible") };
            switch (entry)
            {
                case UserPredicate predicate:
                    properties.Add(new Atom(predicate.IsDynamic ? "dynamic" : "static"));
                    properties.Add(new Compound("number_of_clauses", new Integer(predicate.Clauses.Count)));
                    if (predicate.Table is not null)
                    {
                        properties.Add(new Atom("tabled"));
                    }
                    break;
                case LibraryPredicate predicate:
                    properties.AddRange([new Atom("static"), new Compound("number_of_clauses", new Integer(predicate.Clauses.Count))]);
                    break;
                default:
                    properties.AddRange([new Atom("static"), new Atom("built_in"), new Atom("foreign")]);
                    break;
            }
            foreach (var property in properties)
            {
                yield return (head is not Var || context.Unify(head, HeadOf(indicator))) && context.Unify(arguments[1], property);
            }
        }
    }

    // statistics(Key, Value), with the keys that measure time. The list form gives the time since the start and since the last call, in milliseconds.
    private static bool Statistics(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var state = context.GetState<EverydayState>();
        switch (context.Resolve(arguments[0]))
        {
            case Atom { Name: "runtime" or "process_time" or "system_time" }:
                return SinceLast(ref state.LastCpuTime, CpuTime().TotalMilliseconds);
            case Atom { Name: "walltime" or "real_time" }:
                return SinceLast(ref state.LastWallTime, state.Clock.Elapsed.TotalMilliseconds);
            case Atom { Name: "cputime" or "process_cputime" }:
                return context.Unify(arguments[1], new Float(CpuTime().TotalSeconds));
            case Var:
                throw PrologErrors.InstantiationError();
            case var other:
                throw PrologErrors.DomainError("statistics_key", context.ResolveDeep(other));
        }

        bool SinceLast(ref double last, double now)
        {
            var before = last;
            last = now;
            return context.Unify(arguments[1], ListShape.Build([new Integer((long)now), new Integer((long)(now - before))]));
        }
    }

    // A browser has no process to ask.
    public static TimeSpan CpuTime() => OperatingSystem.IsBrowser() ? TimeSpan.FromMilliseconds(Environment.TickCount64) : Process.GetCurrentProcess().TotalProcessorTime;

    // Parameters>>Body and Free/[Parameters]>>Body, called with more arguments.
    private static Term CallLambda(PredicateContext context, IReadOnlyList<Term> arguments)
        => context.Resolve(arguments[0]) is Compound { Name: "/", ArgumentSpan.Length: 2 } scoped
            ? CallCopy(context, scoped.ArgumentSpan[0], scoped.ArgumentSpan[1], arguments[1], [.. arguments.Skip(2)])
            : CallCopy(context, null, arguments[0], arguments[1], [.. arguments.Skip(2)]);

    // Each call gets a copy of the lambda, so that it does not bind the variables of the lambda for the next one.
    // The variables of "free" are shared with the clause around it.
    private static Term CallCopy(PredicateContext context, Term? free, Term? parameters, Term body, List<Term> extra)
    {
        var shared = free is null ? [] : TermWalker.CollectVariables(context.ResolveDeep(free));
        var copy = (Compound)context.CopyResolved(new Compound("lambda", parameters ?? new Atom(Atom.EmptyListName), body), shared);
        var (rest, goal) = (copy.ArgumentSpan[0], copy.ArgumentSpan[1]);
        var used = 0;
        while (used < extra.Count && rest is Compound { IsListCell: true } cell)
        {
            if (!context.Unify(cell.ArgumentSpan[0], extra[used++]))
            {
                return new Atom("fail");
            }
            rest = cell.ArgumentSpan[1];
        }

        // Arguments beyond the parameters go on to the body, as call/N does.
        return new Compound("call", [goal, .. extra.Skip(used)]);
    }

    private static string RequireKey(PredicateContext context, Term term) => Text.OfAtomic(context.Resolve(term))
        ?? throw (context.Resolve(term) is Var ? PrologErrors.InstantiationError() : PrologErrors.TypeError("atomic", context.ResolveDeep(term)));

    private static BigInteger RequireInteger(PredicateContext context, Term term) => context.Resolve(term) switch
    {
        Integer integer => integer.Value,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw PrologErrors.TypeError("integer", context.ResolveDeep(other)),
    };
}

/// <summary>
/// What the everyday predicates keep for each engine.
/// </summary>
internal sealed class EverydayState
{
    // The time of the last statistics/2, for the second number that it gives.
    public double LastCpuTime;
    public double LastWallTime;

    public Stopwatch Clock { get; } = Stopwatch.StartNew();

    public Random Random { get; set; } = new();

    public HashSet<PredicateIndicator> ArithmeticFunctions { get; } = [];

    public Dictionary<string, Term> Flags { get; } = [];

    public Dictionary<string, long> Symbols { get; } = [];
}
