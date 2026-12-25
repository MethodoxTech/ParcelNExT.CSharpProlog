namespace CSProlog;

/// <summary>
/// Builtin predicates of tabling. The machine does the work. See <see cref="Table"/>.
/// </summary>
internal static class TableBuiltins
{
    // What a directive :- table runs, whether or not the program has a table/1.
    public const string DeclarePredicateName = PredicateIndicator.LibraryPrefix + "table";

    // A program can have facts such as table(oak), so these give way to clauses of the same name.
    public static void Register(PrologEngine engine)
    {
        engine.DefineDeterministicPredicate(DeclarePredicateName, 1, Declare);
        engine.DefineDeterministicPredicate("table", 1, Declare, library: true);
        engine.DefineDeterministicPredicate("abolish_all_tables", 0, static (context, _) =>
        {
            context.Engine.Tables.Clear();
            return true;
        }, library: true);

        // \+ knows about tables, so tnot/1 is another name for it.
        engine.DefineExpandingPredicate("tnot", 1, static (_, arguments) => new Compound("\\+", arguments[0]), library: true);
        engine.DefineDeterministicPredicate("undefined", 0, static (context, _) =>
        {
            context.Bindings.MarkUncertain();
            return true;
        }, library: true);

        // call_delays(Goal, Condition): Condition is true for an answer that is, and undefined for one that is neither true nor false.
        engine.DefineExpandingPredicate("call_delays", 2, static (context, arguments) =>
            new Compound(",", arguments[0], new Compound("$delays", new Integer(context.Bindings.Uncertainty), arguments[1])), library: true);
        engine.DefineDeterministicPredicate("$delays", 2, static (context, arguments) =>
            context.Unify(arguments[1], new Atom(context.Bindings.Uncertainty > ((Integer)context.Resolve(arguments[0])).Value ? "undefined" : "true")));
    }

    // :- table path/2, sp(_, _, min).
    private static bool Declare(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        foreach (var item in DatabaseBuiltins.Declared(context, arguments[0]))
        {
            // The ways of tabling that SWI-Prolog offers after "as" change how much memory and time it takes, not the answers.
            var declared = item is Compound { Name: "as", ArgumentSpan.Length: 2 } options ? context.Resolve(options.ArgumentSpan[0]) : item;
            switch (declared)
            {
                case Compound { Name: "//", ArgumentSpan.Length: 2 } grammar:
                    var indicator = DatabaseBuiltins.RequirePredicateIndicator(context, new Compound("/", grammar.ArgumentSpan));
                    context.Engine.DeclareTabled(new(indicator.Name, indicator.Arity + 2), new(null));
                    break;
                case Compound { Name: not "/" } head:
                    var modes = Array.ConvertAll(head.ArgumentSpan.ToArray(), mode => ModeOf(context, mode));
                    context.Engine.DeclareTabled(PredicateIndicator.Of(head), new(Array.TrueForAll(modes, static mode => mode.Kind is TableModeKind.Index) ? null : modes));
                    break;
                default:
                    context.Engine.DeclareTabled(DatabaseBuiltins.RequirePredicateIndicator(context, declared), new(null));
                    break;
            }
        }
        return true;
    }

    // SWI-Prolog has "last" and "sum" too. They depend on how often and in which order the clauses run, so they are errors here.
    private static TableMode ModeOf(PredicateContext context, Term mode) => context.Resolve(mode) switch
    {
        Var or Atom { Name: "index" } => TableMode.Index,
        Atom { Name: "min" } => new(TableModeKind.Least),
        Atom { Name: "max" } => new(TableModeKind.Greatest),
        Atom { Name: "first" or "-" } => new(TableModeKind.First),
        Compound { Name: "lattice", ArgumentSpan: [var predicate] } => new(TableModeKind.Join, NameOf(context, predicate, 3)),
        Compound { Name: "po", ArgumentSpan: [var predicate] } => new(TableModeKind.Prefer, NameOf(context, predicate, 2)),
        var other => throw PrologErrors.DomainError("table_mode", context.ResolveDeep(other)),
    };

    // Name/Arity, a head such as shorter(_, _, _), or the name.
    private static string NameOf(PredicateContext context, Term predicate, int arity)
    {
        var resolved = context.Resolve(predicate);
        var indicator = resolved switch
        {
            Compound { Name: "/", ArgumentSpan.Length: 2 } => DatabaseBuiltins.RequirePredicateIndicator(context, resolved),
            Atom atom => new(atom.Name, arity),
            Compound head => PredicateIndicator.Of(head),
            Var => throw PrologErrors.InstantiationError(),
            _ => throw PrologErrors.TypeError("predicate_indicator", resolved),
        };
        return indicator.Arity == arity ? indicator.Name : throw PrologErrors.DomainError("table_mode", context.ResolveDeep(resolved));
    }

    // The declaration, for listing/1: path/2, or sp(_, _, min).
    public static Term ToTerm(PredicateIndicator indicator, TableDeclaration declaration) => declaration.Modes is not { } modes
        ? indicator.ToTerm()
        : new Compound(indicator.Name, Array.ConvertAll<TableMode, Term>(modes, static mode => mode.Kind switch
        {
            TableModeKind.Least => new Atom("min"),
            TableModeKind.Greatest => new Atom("max"),
            TableModeKind.First => new Atom("first"),
            TableModeKind.Join => new Compound("lattice", new PredicateIndicator(mode.Predicate!, 3).ToTerm()),
            TableModeKind.Prefer => new Compound("po", new PredicateIndicator(mode.Predicate!, 2).ToTerm()),
            _ => new Var("_"),
        }));
}
