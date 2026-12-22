using System.Numerics;

namespace CSProlog;

/// <summary>
/// The predicates of <c>library(clpfd)</c>: constraints over whole numbers. They work as the manual of SWI-Prolog says, and are written anew here.
/// </summary>
/// <remarks>
/// <see cref="FdPoster"/> reads a constraint, <see cref="FdNet"/> follows what comes of it, each <see cref="FdRule"/> is one kind of rule, and <see cref="FdLabeling"/> searches.
/// </remarks>
internal static class ClpfdLibrary
{
    private const string HookName = PredicateIndicator.LibraryPrefix + "clpfd_hook";

    private static readonly PrologLibrary library = new("Clpfd.pl", Prepare);

    // Once for an engine, whatever number of times a program asks.
    public static void AddTo(PrologEngine engine)
    {
        // The operators come back even where a program has taken them away since.
        AddOperators(SyntaxState.Of(engine).Operators);
        if (!engine.AttributeModules.ContainsKey(FdNet.Module))
        {
            Prepare(engine);
            library.AddTo(engine);
        }
    }

    // What the part that is written in Prolog needs.
    private static void Prepare(PrologEngine engine)
    {
        AddOperators(engine.GetState<SyntaxState>().Operators);
        engine.AttributeModules.Add(FdNet.Module, new FdModule());
        Register(engine);
    }

    private static void AddOperators(OperatorTable operators)
    {
        operators.Add(760, "yfx", "#<==>");
        operators.Add(750, "xfy", "#==>");
        operators.Add(750, "yfx", "#<==");
        operators.Add(740, "yfx", "#\\/");
        operators.Add(730, "yfx", "#\\");
        operators.Add(720, "yfx", "#/\\");
        operators.Add(710, "fy", "#\\");
        operators.Add(700, "xfx", "#>", "#<", "#>=", "#=<", "#=", "#\\=", "in", "ins", "in_set");
        operators.Add(450, "xfx", "..");
        operators.Add(150, "fx", "#");
    }

    private static void Register(PrologEngine engine)
    {
        void Deterministic(string name, int arity, DeterministicPredicate predicate)
        {
            // A program that had a predicate of the name before it asked for the library keeps its own.
            if (!engine.TryGetPredicate(new(name, arity), out _))
            {
                engine.DefineDeterministicPredicate(name, arity, predicate, library: true);
            }
        }

        void Constraint(string name, int arity, Func<FdPoster, IReadOnlyList<Term>, bool> post) => Deterministic(name, arity, (context, arguments) => Post(context, poster => post(poster, arguments)));

        foreach (var comparison in (ReadOnlySpan<string>)["#=", "#\\=", "#<", "#>", "#=<", "#>="])
        {
            Constraint(comparison, 2, (poster, arguments) => poster.PostComparison(comparison, arguments[0], arguments[1]));
        }
        foreach (var (connective, arity) in (ReadOnlySpan<(string, int)>)[("#\\", 1), ("#\\", 2), ("#<==>", 2), ("#==>", 2), ("#<==", 2), ("#\\/", 2), ("#/\\", 2), ("in", 2)])
        {
            Constraint(connective, arity, (poster, arguments) => poster.Post(new Compound(connective, [.. arguments])));
        }
        Constraint("ins", 2, static (poster, arguments) =>
        {
            var domain = poster.ReadDomain(arguments[1]);
            return poster.CellsOf(arguments[0]).TrueForAll(cell => poster.Net.Restrict(cell, domain));
        });
        Constraint("in_set", 2, static (poster, arguments) => poster.Net.Restrict(poster.IntegerCell(arguments[0]), poster.ReadDomain(arguments[1])));
        Constraint("all_different", 1, static (poster, arguments) => Add(poster, new DifferentRule(isStrong: false), poster.CellsOf(arguments[0])));
        Constraint("all_distinct", 1, static (poster, arguments) => Add(poster, new DifferentRule(isStrong: true), poster.CellsOf(arguments[0])));
        Constraint("sum", 3, static (poster, arguments) =>
        {
            var cells = poster.CellsOf(arguments[0]);
            return poster.PostSum(cells, [.. Enumerable.Repeat(BigInteger.One, cells.Count)], RequireComparison(poster, arguments[1]), arguments[2]);
        });
        Constraint("scalar_product", 4, static (poster, arguments) =>
        {
            var factors = IntegersOf(poster, arguments[0]);
            var cells = poster.CellsOf(arguments[1]);
            return factors.Count == cells.Count && poster.PostSum(cells, factors, RequireComparison(poster, arguments[2]), arguments[3]);
        });
        Constraint("chain", 2, static (poster, arguments) => Chain(poster, poster.CellsOf(arguments[0]), RequireComparison(poster, arguments[1])));
        Constraint("lex_chain", 1, static (poster, arguments) =>
        {
            var words = ItemsOf(poster, arguments[0]).ConvertAll(poster.CellsOf);
            for (var i = 1; i < words.Count; i++)
            {
                if (words[i].Count != words[0].Count)
                {
                    throw PrologErrors.DomainError("equal_length_lists", poster.Net.Context.ResolveDeep(arguments[0]));
                }
                poster.Net.Add(new WordOrderRule(), [.. words[i - 1], .. words[i]]);
            }
            return true;
        });
        Constraint("tuples_in", 2, static (poster, arguments) => Tuples(poster, arguments[0], arguments[1]));
        Constraint("element", 3, static (poster, arguments) => Add(poster, new ElementRule(), [poster.IntegerCell(arguments[0]), poster.IntegerCell(arguments[2]), .. poster.CellsOf(arguments[1])]));
        Constraint("serialized", 2, static (poster, arguments) => Serialized(poster, poster.CellsOf(arguments[0]), poster.CellsOf(arguments[1])));
        Constraint("circuit", 1, static (poster, arguments) =>
        {
            var cells = poster.CellsOf(arguments[0]);
            return cells.TrueForAll(cell => poster.Net.Restrict(cell, IntegerSet.Of(1, cells.Count))) && (cells.Count == 0 || (Add(poster, new DifferentRule(isStrong: true), cells) && Add(poster, new CircuitRule(), cells)));
        });
        Constraint("cumulative", 1, static (poster, arguments) => Cumulative(poster, arguments[0], FdNet.Constant(1)));
        Constraint("cumulative", 2, static (poster, arguments) =>
        {
            var limit = FdNet.Constant(1);
            foreach (var option in ItemsOf(poster, arguments[1]))
            {
                limit = poster.Net.Context.Resolve(option) is Compound { Name: "limit", ArgumentSpan: [var most] } ? poster.IntegerCell(most) : throw PrologErrors.DomainError("cumulative_option", poster.Net.Context.ResolveDeep(option));
            }
            return Cumulative(poster, arguments[0], limit);
        });
        Constraint("disjoint2", 1, static (poster, arguments) => Disjoint(poster, ItemsOf(poster, arguments[0])));
        Constraint("global_cardinality", 2, static (poster, arguments) => Cardinality(poster, arguments[0], arguments[1], []));
        Constraint("global_cardinality", 3, static (poster, arguments) => Cardinality(poster, arguments[0], arguments[1], ItemsOf(poster, arguments[2])));

        void Search(string name, int arity, Func<PredicateContext, IReadOnlyList<Term>, IEnumerable<bool>> search)
        {
            if (!engine.TryGetPredicate(new(name, arity), out _))
            {
                engine.DefineNondeterministicPredicate(name, arity, (context, arguments) => search(context, arguments), library: true);
            }
        }

        Search("label", 1, static (context, arguments) => Label(context, arguments[0], []));
        Search("labeling", 2, static (context, arguments) => Label(context, arguments[1], ListShape.RequireProper(context, arguments[0])));
        Search("indomain", 1, static (context, arguments) => Label(context, Term.CreateList(arguments[0]), []));

        Deterministic("fd_var", 1, static (context, arguments) => context.Resolve(arguments[0]) is Var variable && FdNet.Read(context, variable).Domain is not null);
        Deterministic("fd_inf", 2, static (context, arguments) => context.Unify(arguments[1], DomainOf(context, arguments[0]).Min.ToTerm()));
        Deterministic("fd_sup", 2, static (context, arguments) => context.Unify(arguments[1], DomainOf(context, arguments[0]).Max.ToTerm()));
        Deterministic("fd_size", 2, static (context, arguments) => context.Unify(arguments[1], DomainOf(context, arguments[0]).Size.ToTerm()));
        Deterministic("fd_dom", 2, static (context, arguments) => context.Unify(arguments[1], RangesOf(DomainOf(context, arguments[0]))));
        Deterministic("fd_set", 2, static (context, arguments) => context.Unify(arguments[1], RangesOf(DomainOf(context, arguments[0]))));
        Deterministic("fd_degree", 2, static (context, arguments)
            => context.Unify(arguments[1], new Integer(context.Resolve(arguments[0]) is Var variable ? FdNet.RulesIn(context, FdNet.Read(context, variable).Links).Count() : 0)));
        RegisterSets(Deterministic);
        engine.DefineDeterministicPredicate(HookName, 2, static (context, arguments) => Bound(context, arguments[0], arguments[1]));
    }

    // Runs a call that adds something: reads it, follows what comes of it, and writes down what is left.
    private static bool Post(PredicateContext context, Func<FdPoster, bool> post)
    {
        var net = new FdNet(context);
        var poster = new FdPoster(net);
        if (!post(poster) || !net.Propagate())
        {
            return false;
        }
        net.Commit();
        return poster.Same.TrueForAll(pair => context.Unify(pair.Left, pair.Right));
    }

    // A variable was bound: to a number that has to be in its domain, or to another variable, which then has what both had.
    private static bool Bound(PredicateContext context, Term attribute, Term other)
    {
        var net = new FdNet(context);
        var (domain, links) = FdNet.Read(context, attribute);
        switch (context.Resolve(other))
        {
            case Integer integer when !domain.Contains(integer.Value):
                return false;
            case Var variable:
                var cell = net.CellOf(variable);
                if (!net.Restrict(cell, domain))
                {
                    return false;
                }
                net.Join(cell, links);
                break;
            case not Integer:
                // It is the binding that is wrong, and not a predicate that this would be the name of.
                throw new PrologException(new Compound("error", new Compound("type_error", new Atom("integer"), context.ResolveDeep(other)), new Var("_")));
        }
        net.Wake(links);
        if (!net.Propagate())
        {
            return false;
        }
        net.Commit();
        return true;
    }

    private static bool Add(FdPoster poster, FdRule rule, List<FdCell> cells)
    {
        poster.Net.Add(rule, [.. cells]);
        return true;
    }

    private static List<Term> ItemsOf(FdPoster poster, Term list) => ListShape.RequireProper(poster.Net.Context, list);

    private static List<BigInteger> IntegersOf(FdPoster poster, Term list) => ItemsOf(poster, list).ConvertAll(item => poster.Net.Context.Resolve(item) switch
    {
        Integer integer => integer.Value,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw PrologErrors.TypeError("integer", poster.Net.Context.ResolveDeep(other)),
    });

    private static string RequireComparison(FdPoster poster, Term name) => poster.Net.Context.Resolve(name) switch
    {
        Atom atom when FdPoster.IsComparison(atom.Name) => atom.Name,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw PrologErrors.DomainError("scalar_product_relation", poster.Net.Context.ResolveDeep(other)),
    };

    private static bool Chain(FdPoster poster, List<FdCell> cells, string comparison)
    {
        for (var i = 1; i < cells.Count; i++)
        {
            poster.PostComparison(comparison, cells[i - 1].Term, cells[i].Term);
        }
        return true;
    }

    private static bool Tuples(FdPoster poster, Term tuples, Term relation)
    {
        var rows = ItemsOf(poster, relation).Select(row => IntegersOf(poster, row).ToArray()).ToArray();
        foreach (var tuple in ItemsOf(poster, tuples))
        {
            var cells = poster.CellsOf(tuple);
            var own = Array.FindAll(rows, row => row.Length == cells.Count);
            if (own.Length == 0)
            {
                return false;
            }
            poster.Net.Add(new TableRule(own), [.. cells]);
        }
        return true;
    }

    // Of any two tasks one is over when the other starts.
    private static bool Serialized(FdPoster poster, List<FdCell> starts, List<FdCell> durations)
    {
        if (starts.Count != durations.Count || !durations.TrueForAll(cell => poster.Net.AtLeast(cell, 0)))
        {
            return false;
        }
        for (var i = 0; i < starts.Count; i++)
        {
            for (var j = i + 1; j < starts.Count; j++)
            {
                poster.Net.Add(new AnyOfSumsRule(isPart: true, Before, Before), starts[i], durations[i], starts[j], starts[j], durations[j], starts[i]);
            }
        }
        poster.Net.Add(new NoOverlapRule(), [.. starts, .. durations]);
        return true;
    }

    // A + B =< C.
    private static LinearRule Before { get; } = new([1, 1, -1], FdRelation.AtMost, 0);

    private static bool Disjoint(FdPoster poster, List<Term> rectangles)
    {
        var context = poster.Net.Context;
        var sides = rectangles.ConvertAll(rectangle => context.Resolve(rectangle) is Compound { ArgumentSpan: [var x, var width, var y, var height] }
            ? (X: poster.IntegerCell(x), Width: poster.IntegerCell(width), Y: poster.IntegerCell(y), Height: poster.IntegerCell(height))
            : throw PrologErrors.TypeError("rectangle", context.ResolveDeep(rectangle)));
        for (var i = 0; i < sides.Count; i++)
        {
            for (var j = i + 1; j < sides.Count; j++)
            {
                var (a, b) = (sides[i], sides[j]);
                poster.Net.Add(new AnyOfSumsRule(isPart: false, Before, Before, Before, Before), a.X, a.Width, b.X, b.X, b.Width, a.X, a.Y, a.Height, b.Y, b.Y, b.Height, a.Y);
            }
        }
        return true;
    }

    private static bool Cumulative(FdPoster poster, Term list, FdCell limit)
    {
        var context = poster.Net.Context;
        var (starts, durations, ends, uses) = (new List<FdCell>(), new List<FdCell>(), new List<FdCell>(), new List<FdCell>());
        foreach (var item in ItemsOf(poster, list))
        {
            if (context.Resolve(item) is not Compound { Name: "task", ArgumentSpan: [var start, var duration, var end, var use, _] })
            {
                throw PrologErrors.TypeError("task", context.ResolveDeep(item));
            }
            starts.Add(poster.IntegerCell(start));
            durations.Add(poster.IntegerCell(duration));
            ends.Add(poster.IntegerCell(end));
            uses.Add(poster.IntegerCell(use));
            if (!poster.Net.AtLeast(durations[^1], 1) || !poster.Net.AtLeast(uses[^1], 0))
            {
                return false;
            }
            poster.Net.Add(new LinearRule([1, 1, -1], FdRelation.Equal, 0), starts[^1], durations[^1], ends[^1]);
        }
        poster.Net.Add(new CapacityRule(), [.. starts, .. durations, .. ends, .. uses, limit]);
        return poster.Net.AtLeast(limit, 0);
    }

    private static bool Cardinality(FdPoster poster, Term list, Term pairs, List<Term> options)
    {
        var context = poster.Net.Context;
        var cells = poster.CellsOf(list);
        var (keys, numbers) = (new List<BigInteger>(), new List<FdCell>());
        foreach (var pair in ItemsOf(poster, pairs))
        {
            if (context.Resolve(pair) is not Compound { Name: "-", ArgumentSpan: [var key, var number] } || context.Resolve(key) is not Integer { Value: var value } || keys.Contains(value))
            {
                throw PrologErrors.TypeError("cardinality_pair", context.ResolveDeep(pair));
            }
            keys.Add(value);
            numbers.Add(poster.IntegerCell(number));
        }
        var domain = IntegerSet.Of(keys);
        if (!cells.TrueForAll(cell => poster.Net.Restrict(cell, domain)))
        {
            return false;
        }
        for (var i = 0; i < keys.Count; i++)
        {
            poster.Net.Add(new CountRule(keys[i]), [numbers[i], .. cells]);
        }
        poster.Net.Add(new LinearRule([.. numbers.Select(static _ => BigInteger.One)], FdRelation.Equal, cells.Count), [.. numbers]);
        foreach (var option in options)
        {
            switch (context.Resolve(option))
            {
                case Compound { Name: "consistency", ArgumentSpan.Length: 1 }:
                    break;
                case Compound { Name: "cost", ArgumentSpan: [var cost, var matrix] }:
                    // One row for each variable and one column for each key, and what is paid is the one of its row under the key it has.
                    var rows = ItemsOf(poster, matrix).ConvertAll(row => IntegersOf(poster, row));
                    if (rows.Count != cells.Count || rows.Exists(row => row.Count != keys.Count))
                    {
                        return false;
                    }
                    var paid = cells.ConvertAll(_ => poster.Net.NewCell());
                    for (var i = 0; i < cells.Count; i++)
                    {
                        poster.Net.Add(new TableRule([.. keys.Select((key, k) => new[] { key, rows[i][k] })]), cells[i], paid[i]);
                    }
                    poster.Net.Add(new LinearRule([.. paid.Select(static _ => BigInteger.One), -1], FdRelation.Equal, 0), [.. paid, poster.IntegerCell(cost)]);
                    break;
                default:
                    throw PrologErrors.DomainError("global_cardinality_option", context.ResolveDeep(option));
            }
        }
        return true;
    }

    private static IEnumerable<bool> Label(PredicateContext context, Term variables, List<Term> options)
    {
        var (selection, isFromAbove, branching) = (default(FdSelection?), default(bool?), default(FdBranching?));
        var objectives = new List<(Term, bool)>();
        foreach (var item in options)
        {
            var option = context.Resolve(item);
            switch (option)
            {
                case Atom { Name: "leftmost" or "ff" or "ffc" or "min" or "max" } atom when selection is null:
                    selection = atom.Name switch { "ff" => FdSelection.FirstFail, "ffc" => FdSelection.MostConstrained, "min" => FdSelection.Smallest, "max" => FdSelection.Largest, _ => FdSelection.Leftmost };
                    break;
                case Atom { Name: "up" or "down" } atom when isFromAbove is null:
                    isFromAbove = atom.Name == "down";
                    break;
                case Atom { Name: "step" or "enum" or "bisect" } atom when branching is null:
                    branching = atom.Name switch { "enum" => FdBranching.Enumerate, "bisect" => FdBranching.Bisect, _ => FdBranching.Step };
                    break;
                case Compound { Name: "min" or "max", ArgumentSpan: [var expression] } objective:
                    objectives.Add((expression, objective.Name == "max"));
                    break;
                case Var:
                    throw PrologErrors.InstantiationError();
                default:
                    throw PrologErrors.DomainError("labeling_option", context.ResolveDeep(option));
            }
        }
        var labeling = new FdLabeling(context, selection ?? FdSelection.Leftmost, isFromAbove ?? false, branching ?? FdBranching.Step);
        return labeling.TryBegin(variables, objectives) ? labeling.Run() : [];
    }

    private static IntegerSet DomainOf(PredicateContext context, Term term) => context.Resolve(term) switch
    {
        Integer integer => IntegerSet.Of(integer.Value),
        Var variable => FdNet.Read(context, variable).Domain ?? IntegerSet.All,
        var other => throw PrologErrors.TypeError("integer", context.ResolveDeep(other)),
    };

    // The domain of a number is written as one from it to itself.
    private static Term RangesOf(IntegerSet set) => set.IsSingle ? new Compound("..", set.Min.ToTerm(), set.Max.ToTerm()) : set.ToTerm();

    // The sets that fd_set/2 gives and in_set/2 takes. They are domains as in/2 has them, so a program can write one, and read one that is printed.
    private static void RegisterSets(Action<string, int, DeterministicPredicate> define)
    {
        static IntegerSet Read(PredicateContext context, Term term) => new FdPoster(new FdNet(context)).ReadDomain(term);

        static BigInteger Number(PredicateContext context, Term term) => context.Resolve(term) switch
        {
            Integer integer => integer.Value,
            Var => throw PrologErrors.InstantiationError(),
            var other => throw PrologErrors.TypeError("integer", context.ResolveDeep(other)),
        };

        void Making(string name, int arity, Func<PredicateContext, IReadOnlyList<Term>, IntegerSet> make) => define(name, arity, (context, arguments) => context.Unify(arguments[^1], RangesOf(make(context, arguments))));

        void Asking(string name, int arity, Func<PredicateContext, IReadOnlyList<Term>, bool> ask) => define(name, arity, (context, arguments) => ask(context, arguments));

        Asking("is_fdset", 1, static (context, arguments) =>
        {
            try
            {
                return Read(context, arguments[0]) is not null;
            }
            catch (PrologException)
            {
                return false;
            }
        });
        Asking("empty_fdset", 1, static (context, arguments) => context.Resolve(arguments[0]) is Var ? context.Unify(arguments[0], IntegerSet.Empty.ToTerm()) : Read(context, arguments[0]).IsEmpty);
        Asking("empty_interval", 2, static (context, arguments) => Read(context, new Compound("..", arguments[0], arguments[1])).IsEmpty);
        Asking("fdset_interval", 3, static (context, arguments) => context.Resolve(arguments[0]) is Var
            ? context.Unify(arguments[0], RangesOf(Read(context, new Compound("..", arguments[1], arguments[2]))))
            : Read(context, arguments[0]) is { Ranges.Count: 1 } set && context.Unify(arguments[1], set.Min.ToTerm()) && context.Unify(arguments[2], set.Max.ToTerm()));
        Asking("fdset_singleton", 2, static (context, arguments) => context.Resolve(arguments[0]) is Var
            ? context.Unify(arguments[0], RangesOf(IntegerSet.Of(Number(context, arguments[1]))))
            : Read(context, arguments[0]) is { IsSingle: true } set && context.Unify(arguments[1], set.Min.ToTerm()));
        Asking("fdset_parts", 4, static (context, arguments) =>
        {
            if (context.Resolve(arguments[0]) is Var)
            {
                return context.Unify(arguments[0], RangesOf(Read(context, new Compound("..", arguments[1], arguments[2])).Union(Read(context, arguments[3]))));
            }
            var set = Read(context, arguments[0]);
            return !set.IsEmpty && context.Unify(arguments[1], set.Ranges[0].Low.ToTerm()) && context.Unify(arguments[2], set.Ranges[0].High.ToTerm())
                && context.Unify(arguments[3], RangesOf(set.Ranges.Count == 1 ? IntegerSet.Empty : set.AtLeast(set.Ranges[1].Low)));
        });
        Asking("fdset_min", 2, static (context, arguments) => Read(context, arguments[0]) is { IsEmpty: false } set && context.Unify(arguments[1], set.Min.ToTerm()));
        Asking("fdset_max", 2, static (context, arguments) => Read(context, arguments[0]) is { IsEmpty: false } set && context.Unify(arguments[1], set.Max.ToTerm()));
        Asking("fdset_size", 2, static (context, arguments) => context.Unify(arguments[1], Read(context, arguments[0]).Size.ToTerm()));
        Asking("fdset_to_list", 2, static (context, arguments) => Read(context, arguments[0]) is { IsFinite: true } set ? context.Unify(arguments[1], ListShape.Build(set.Values().Select(static value => (Term)new Integer(value)))) : throw PrologErrors.InstantiationError());
        Asking("fdset_disjoint", 2, static (context, arguments) => Read(context, arguments[0]).Intersect(Read(context, arguments[1])).IsEmpty);
        Asking("fdset_intersect", 2, static (context, arguments) => !Read(context, arguments[0]).Intersect(Read(context, arguments[1])).IsEmpty);
        Asking("fdset_eq", 2, static (context, arguments) => Read(context, arguments[0]).Equals(Read(context, arguments[1])));
        Asking("fdset_subset", 2, static (context, arguments) => Read(context, arguments[0]) is var set && set.Intersect(Read(context, arguments[1])).Equals(set));
        Making("list_to_fdset", 2, static (context, arguments) => IntegerSet.Of(ListShape.RequireProper(context, arguments[0]).Select(item => Number(context, item))));
        Making("range_to_fdset", 2, static (context, arguments) => Read(context, arguments[0]));
        Making("fdset_to_range", 2, static (context, arguments) => Read(context, arguments[0]));
        Making("fdset_add_element", 3, static (context, arguments) => Read(context, arguments[0]).Union(IntegerSet.Of(Number(context, arguments[1]))));
        Making("fdset_del_element", 3, static (context, arguments) => Read(context, arguments[0]).Without(Number(context, arguments[1])));
        Making("fdset_intersection", 3, static (context, arguments) => Read(context, arguments[0]).Intersect(Read(context, arguments[1])));
        Making("fdset_subtract", 3, static (context, arguments) => Read(context, arguments[0]).Intersect(Read(context, arguments[1]).Complement()));
        Making("fdset_union", 3, static (context, arguments) => Read(context, arguments[0]).Union(Read(context, arguments[1])));
        Making("fdset_union", 2, static (context, arguments) => ListShape.RequireProper(context, arguments[0]).Aggregate(IntegerSet.Empty, (all, set) => all.Union(Read(context, set))));
        Making("fdset_complement", 2, static (context, arguments) => Read(context, arguments[0]).Complement());
    }

    /// <summary>
    /// The attribute that a variable of the library has.
    /// </summary>
    private sealed class FdModule : AttributeModule
    {
        public override Term Hook(Term value, Term other) => new Compound(HookName, value, other);

        // The domain, and the rules that are not settled by the domains alone, each once.
        public override Func<Var, Term, IEnumerable<Term>> Residue(PredicateContext context, IReadOnlySet<Var>? wanted)
        {
            var net = new FdNet(context) { IsTelling = true };
            var said = new HashSet<FdLink>();
            return (variable, _) =>
            {
                var cell = net.CellOf(variable);
                var goals = new List<Term>();
                foreach (var link in net.LinksOf(cell))
                {
                    if (said.Add(link) && link.Rule.Propagate(net, link) && !link.IsDead && link.Rule.ToGoal([.. link.Cells.Select(static other => other.Term)]) is { } goal)
                    {
                        goals.Add(goal);
                    }
                }
                if (!cell.Domain.IsAll || net.LinksOf(cell).TrueForAll(static link => link.IsDead))
                {
                    goals.Insert(0, new Compound("in", variable, cell.Domain.ToTerm()));
                }
                return goals;
            };
        }
    }
}
