namespace CSProlog;

/// <summary>
/// Predicates that are written in Prolog: those that every engine has, in <c>Library.pl</c>, and those of a library that a program asks for.
/// </summary>
/// <remarks>
/// A text is read once for the process, and all engines share its clauses. A program can define a predicate of its own by the name of one here,
/// or of any other library predicate, and gets its own. The library must not notice, so its clauses call one another, and the library predicates
/// written in C#, by private names that start with <see cref="PredicateIndicator.LibraryPrefix"/>.
/// </remarks>
internal sealed class PrologLibrary
{
    private readonly Lazy<(Dictionary<PredicateIndicator, ClauseList> Clauses, HashSet<PredicateIndicator> Builtins)> library;

    // "prepare" gives an engine what the text needs besides what every engine has: the operators it is written with, and the predicates in C# it calls.
    public PrologLibrary(string name, Action<PrologEngine>? prepare = null) => this.library = new(() => Read(name, prepare));

    // What every engine has.
    public static PrologLibrary Everyday { get; } = new("Library.pl");

    public void AddTo(PrologEngine engine)
    {
        var (clauses, builtins) = this.library.Value;
        foreach (var indicator in builtins)
        {
            if (engine.TryGetPredicate(indicator, out var entry) && !engine.TryGetPredicate(new(PrivateName(indicator.Name), indicator.Arity), out _))
            {
                engine.Define(PrivateName(indicator.Name), indicator.Arity, entry);
            }
        }
        foreach (var (indicator, predicateClauses) in clauses)
        {
            var predicate = new LibraryPredicate(PrivateName(indicator.Name), predicateClauses);
            engine.Define(PrivateName(indicator.Name), indicator.Arity, predicate);

            // A helper, whose name ends with an underscore, has only its private name. A program that has a predicate of the name keeps it.
            if (!indicator.Name.EndsWith('_') && !engine.TryGetPredicate(indicator, out _))
            {
                engine.Define(indicator.Name, indicator.Arity, predicate);
            }
        }
    }

    private static string PrivateName(string name) => PredicateIndicator.LibraryPrefix + name;

    private static (Dictionary<PredicateIndicator, ClauseList> Clauses, HashSet<PredicateIndicator> Builtins) Read(string name, Action<PrologEngine>? prepare)
    {
        using var stream = typeof(PrologLibrary).Assembly.GetManifestResourceStream(name)!;
        using var text = new StreamReader(stream);

        // An engine without the library, to know which of the predicates that the library calls can be replaced. One for a library that a program asks for has the everyday one.
        var engine = new PrologEngine();
        var state = SyntaxState.CreateWithoutLibrary(engine);
        if (prepare is not null)
        {
            Everyday.AddTo(engine);
            prepare(engine);
        }
        var reader = new PrologReader(text.ReadToEnd(), state);
        var parts = new List<(Term Head, Term Body)>();
        while (reader.ReadClause() is { } clause)
        {
            var (head, body, _) = PrologEngine.SplitClause(clause);
            parts.Add((head, body));
        }
        var defined = parts.Select(part => PredicateIndicator.Of(part.Head)).ToHashSet();
        var builtins = new HashSet<PredicateIndicator>();
        var clauses = parts.GroupBy(part => PredicateIndicator.Of(part.Head))
            .ToDictionary(group => group.Key, group => new ClauseList(group.Select(part => new Clause(((Compound)part.Head).Rename(PrivateName(group.Key.Name)), Rename(part.Body)))));
        return (clauses, builtins);

        Term Rename(Term goal)
        {
            if (goal is not (Atom or Compound))
            {
                return goal;
            }
            var indicator = PredicateIndicator.Of(goal);
            var arguments = goal is Compound compound ? compound.ArgumentSpan.ToArray() : [];
            foreach (var position in Expansion.GoalArguments(indicator))
            {
                arguments[position] = Rename(arguments[position]);
            }
            if (defined.Contains(indicator) || (engine.TryGetPredicate(indicator, out var entry) && entry.IsLibrary))
            {
                if (!defined.Contains(indicator))
                {
                    builtins.Add(indicator);
                }
                return arguments.Length == 0 ? new Atom(PrivateName(indicator.Name)) : new Compound(PrivateName(indicator.Name), arguments);
            }
            return arguments.Length == 0 ? goal : new Compound(indicator.Name, arguments);
        }
    }
}
