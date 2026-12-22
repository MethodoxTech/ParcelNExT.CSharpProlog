using System.Numerics;

namespace CSProlog;

/// <summary>
/// The predicates of <c>library(clpq)</c> and <c>library(clpr)</c>: linear constraints over fractions and over the reals. They work as the manuals of SWI-Prolog and
/// SICStus Prolog say of the system of Christian Holzbaur, and are written anew here.
/// </summary>
/// <remarks>
/// <see cref="LinearReader"/> reads a constraint, <see cref="LinearNet"/> brings together what a call has to do with, <see cref="LinearStore"/> knows what linear constraints
/// come to, a <see cref="WaitingRule"/> is one that is not linear yet, and <see cref="LinearAnswer"/> says what is left. Both libraries work with fractions. That of the
/// reals takes floats in and gives floats out, so that nothing is lost on the way between.
/// </remarks>
internal static class ClpqLibrary
{
    public const string Rationals = "clpq";
    public const string Reals = "clpr";

    private const string HookName = PredicateIndicator.LibraryPrefix + "linear_hook";

    // The library that a program asked for last has the names. Both can be called with the module in front, as in clpq:{X > 3}.
    public static void AddTo(PrologEngine engine, string module)
    {
        if (!engine.AttributeModules.ContainsKey(module))
        {
            engine.AttributeModules.Add(module, new LinearModule(module));
            engine.DefineDeterministicPredicate(HookName + module, 2, (context, arguments) => Bound(context, module, arguments[0], arguments[1]));
        }
        Register(engine, module);
    }

    private static void Register(PrologEngine engine, string module)
    {
        void Deterministic(string name, int arity, DeterministicPredicate predicate)
        {
            var own = new PredicateIndicator(PredicateIndicator.ModuleName(module, name), arity);
            if (!engine.TryGetPredicate(own, out var entry))
            {
                engine.DefineDeterministicPredicate(own.Name, arity, predicate, library: true);
                engine.TryGetPredicate(own, out entry);
            }

            // A program that had a predicate of the name before it asked for the library keeps its own.
            if (!engine.TryGetPredicate(new(name, arity), out var known) || known.IsLibrary)
            {
                engine.Redefine(name, arity, entry!);
            }
        }

        Deterministic("{}", 1, (context, arguments) => Add(context, module, arguments[0]));
        Deterministic("entailed", 1, (context, arguments) => IsEntailed(context, module, arguments[0]));
        foreach (var (name, isLargest) in (ReadOnlySpan<(string, bool)>)[("sup", true), ("inf", false)])
        {
            Deterministic(name, 2, (context, arguments) => Extreme(context, module, isLargest, arguments[0], arguments[1], null, null));
            Deterministic(name, 4, (context, arguments) => Extreme(context, module, isLargest, arguments[0], arguments[1], arguments[2], arguments[3]));
        }
        Deterministic("maximize", 1, (context, arguments) => Optimize(context, module, isLargest: true, arguments[0]));
        Deterministic("minimize", 1, (context, arguments) => Optimize(context, module, isLargest: false, arguments[0]));
        Deterministic("bb_inf", 3, (context, arguments) => WholeInfimum(context, module, arguments[0], arguments[1], arguments[2], null));
        Deterministic("bb_inf", 4, (context, arguments) => WholeInfimum(context, module, arguments[0], arguments[1], arguments[2], arguments[3]));

        // The last argument says how near to a whole number is near enough. Here nothing is lost, so it has to be one.
        Deterministic("bb_inf", 5, (context, arguments) => WholeInfimum(context, module, arguments[0], arguments[1], arguments[2], arguments[3]));
        Deterministic("dump", 3, (context, arguments) => Dump(context, module, arguments[0], arguments[1], arguments[2]));

        // Says which variables an answer had best be told in. The order in which they came is good enough here.
        Deterministic("ordering", 1, static (_, _) => true);
        Deterministic("clp_type", 2, static (context, arguments)
            => context.Resolve(arguments[0]) is Var variable
            && ((string[])[Rationals, Reals]).FirstOrDefault(own => Attribute.Find(variable.Attributes, own) is not null) is { } type
            && context.Unify(arguments[1], new Atom(type)));
    }

    private static bool Add(PredicateContext context, string module, Term constraints)
    {
        // A choice between constraints is one between goals.
        if (Split(context, constraints, ";") is { } choice)
        {
            Term Own(Term goal) => new Compound(PredicateIndicator.ModuleName(module, "{}"), goal);
            return context.Continue(new Compound(";", Own(choice.Left), Own(choice.Right)));
        }
        if (Split(context, constraints, ",") is { } pair && HasChoice(context, constraints))
        {
            Term Own(Term goal) => new Compound(PredicateIndicator.ModuleName(module, "{}"), goal);
            return context.Continue(new Compound(",", Own(pair.Left), Own(pair.Right)));
        }
        var net = new LinearNet(context, module);
        return new LinearReader(net).Post(constraints) && net.Settle() && net.Commit();
    }

    private static (Term Left, Term Right)? Split(PredicateContext context, Term term, string name)
        => context.Resolve(term) is Compound { ArgumentSpan: [var left, var right] } both && both.Name == name ? (left, right) : null;

    private static bool HasChoice(PredicateContext context, Term constraints)
    {
        while (Split(context, constraints, ",") is { } pair)
        {
            if (HasChoice(context, pair.Left))
            {
                return true;
            }
            constraints = pair.Right;
        }
        return Split(context, constraints, ";") is not null;
    }

    // A variable was bound, to a number or to another variable. What it was is known from the system it is in, which still names it.
    private static bool Bound(PredicateContext context, string module, Term attribute, Term other)
    {
        var net = new LinearNet(context, module);
        net.Load(attribute);
        if (context.Resolve(other) is Var variable)
        {
            net.ColumnOf(variable);
        }
        return net.Settle() && net.Commit();
    }

    // Whether the opposite cannot be.
    private static bool IsEntailed(PredicateContext context, string module, Term constraint)
    {
        if (Split(context, constraint, ",") is { } pair)
        {
            return IsEntailed(context, module, pair.Left) && IsEntailed(context, module, pair.Right);
        }
        var net = new LinearNet(context, module);
        var (difference, relation) = new LinearReader(net).ReadComparison(constraint);
        if (!net.Settle())
        {
            return false;
        }
        return !(relation switch
        {
            LinearRelation.Equal => net.Post(difference, LinearRelation.NotEqual),
            LinearRelation.NotEqual => net.Post(difference, LinearRelation.Equal),
            LinearRelation.AtMost => net.Post(difference.Times(-1), LinearRelation.Below),
            _ => net.Post(difference.Times(-1), LinearRelation.AtMost),
        } && net.Settle());
    }

    // Fails when there is no limit.
    private static bool Extreme(PredicateContext context, string module, bool isLargest, Term expression, Term limit, Term? vector, Term? vertex)
    {
        var net = new LinearNet(context, module);
        var reader = new LinearReader(net);
        var form = reader.ReadLinear(expression);
        var others = vector is null ? [] : ListShape.RequireProper(context, vector).ConvertAll(reader.ReadLinear);
        var (value, point) = net.Store.Maximize(isLargest ? form : form.Times(-1));
        return value is { } found
            && context.Unify(limit, net.ToTerm(isLargest ? found : -found))
            && (vertex is null || context.Unify(vertex, ListShape.Build(others.Select(other => net.ToTerm(net.Store.Reduce(other).ValueAt(point))))));
    }

    // Has an expression be as large, or as small, as it can be. That fails when it only comes near.
    private static bool Optimize(PredicateContext context, string module, bool isLargest, Term expression)
    {
        var net = new LinearNet(context, module);
        var form = new LinearReader(net).ReadLinear(expression);
        return net.Store.Maximize(isLargest ? form : form.Times(-1)).Value is { } value
            && net.Post(form.Plus(isLargest ? -value : value), LinearRelation.Equal) && net.Settle() && net.Commit();
    }

    // The least value of an expression when some variables are whole numbers, and what they are then.
    private static bool WholeInfimum(PredicateContext context, string module, Term whole, Term expression, Term infimum, Term? vertex)
    {
        var net = new LinearNet(context, module);
        var reader = new LinearReader(net);
        var goal = reader.ReadLinear(expression);
        var forms = ListShape.RequireProper(context, whole).ConvertAll(reader.ReadLinear);
        return new WholeSearch(net.Store, [.. forms.Select(net.Store.Reduce)], context.CancellationToken).Minimize(net.Store.Reduce(goal)) is var (value, values)
            && context.Unify(infimum, net.ToTerm(value))
            && (vertex is null || context.Unify(vertex, ListShape.Build(values.Select(net.ToTerm))));
    }

    // The constraints between some variables, with others in their place.
    private static bool Dump(PredicateContext context, string module, Term target, Term names, Term constraints)
    {
        var net = new LinearNet(context, module);
        var variables = ListShape.RequireProper(context, target).ConvertAll(item => context.Resolve(item) as Var ?? throw AttributeBuiltins.UninstantiationError(context.ResolveDeep(item)));
        var others = variables.ConvertAll(_ => (Term)context.NewVariable());
        if (!context.Unify(names, ListShape.Build(others)))
        {
            return false;
        }
        var columns = variables.ConvertAll(net.ColumnOf);
        return context.Unify(constraints, ListShape.Build(LinearAnswer.Tell(net, columns, column => columns.IndexOf(column) is >= 0 and var at ? others[at] : net.Variables[column])));
    }

    /// <summary>
    /// The attribute that a variable of the libraries has.
    /// </summary>
    private sealed class LinearModule(string module) : AttributeModule
    {
        public override bool LeavesOut => true;

        // The attribute of the root is asked for itself, and there is nothing to do when one becomes another: that is what brings two systems together.
        public override Term Hook(Term value, Term other) => value is Var ? new Compound(HookName + module, value, other) : new Atom("true");

        // The root says it for all of its variables.
        public override Func<Var, Term, IEnumerable<Term>> Residue(PredicateContext context, IReadOnlySet<Var>? wanted) => (variable, value) =>
        {
            if (value is Var)
            {
                return [];
            }
            var net = new LinearNet(context, module);
            net.Load(variable);
            var columns = wanted is null ? null : Enumerable.Range(0, net.Variables.Count).Where(column => net.Variables[column] is Var own && wanted.Contains(own));
            return LinearAnswer.Tell(net, columns, column => net.Variables[column]).Select(static constraint => new Compound("{}", constraint));
        };
    }
}
