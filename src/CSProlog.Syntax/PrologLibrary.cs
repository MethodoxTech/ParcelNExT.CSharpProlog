using System.Collections.Immutable;

namespace CSProlog;

/// <summary>
/// The predicates that every engine has and that are written in Prolog, in <c>Library.pl</c>.
/// </summary>
/// <remarks>
/// The text is read once for the process, and all engines share its clauses. A program can define a predicate of its own by the name of one here,
/// or of any other library predicate, and gets its own. The library must not notice, so its clauses call one another, and the library predicates
/// written in C#, by private names that start with <see cref="PredicateIndicator.LibraryPrefix"/>.
/// </remarks>
internal static class PrologLibrary
{
    private static readonly Lazy<(Dictionary<PredicateIndicator, ImmutableList<Clause>> Clauses, HashSet<PredicateIndicator> Builtins)> library = new(Read);

    public static void AddTo(PrologEngine engine)
    {
        var (clauses, builtins) = library.Value;
        foreach (var indicator in builtins)
        {
            engine.TryGetPredicate(indicator, out var entry);
            engine.Define(PrivateName(indicator.Name), indicator.Arity, entry!);
        }
        foreach (var (indicator, predicateClauses) in clauses)
        {
            var predicate = new LibraryPredicate(PrivateName(indicator.Name), predicateClauses);
            engine.Define(PrivateName(indicator.Name), indicator.Arity, predicate);

            // A helper, whose name ends with an underscore, has only its private name.
            if (!indicator.Name.EndsWith('_'))
            {
                engine.Define(indicator.Name, indicator.Arity, predicate);
            }
        }
    }

    private static string PrivateName(string name) => PredicateIndicator.LibraryPrefix + name;

    private static (Dictionary<PredicateIndicator, ImmutableList<Clause>> Clauses, HashSet<PredicateIndicator> Builtins) Read()
    {
        using var stream = typeof(PrologLibrary).Assembly.GetManifestResourceStream("Library.pl")!;
        using var text = new StreamReader(stream);

        // An engine without the library, to know which of the predicates that the library calls can be replaced.
        var engine = new PrologEngine();
        var reader = new PrologReader(text.ReadToEnd(), SyntaxState.CreateWithoutLibrary(engine));
        var parts = new List<(Term Head, Term Body)>();
        while (reader.ReadClause() is { } clause)
        {
            parts.Add(PrologEngine.SplitClause(clause));
        }
        var defined = parts.Select(part => PredicateIndicator.Of(part.Head)).ToHashSet();
        var builtins = new HashSet<PredicateIndicator>();
        var clauses = parts.GroupBy(part => PredicateIndicator.Of(part.Head))
            .ToDictionary(group => group.Key, group => group.Select(part => new Clause(((Compound)part.Head).Rename(PrivateName(group.Key.Name)), Rename(part.Body))).ToImmutableList());
        return (clauses, builtins);

        Term Rename(Term goal)
        {
            if (goal is not (Atom or Compound))
            {
                return goal;
            }
            var indicator = PredicateIndicator.Of(goal);
            var arguments = goal is Compound compound ? compound.ArgumentSpan.ToArray() : [];
            if (defined.Contains(indicator) || (engine.TryGetPredicate(indicator, out var entry) && entry.IsLibrary))
            {
                if (!defined.Contains(indicator))
                {
                    builtins.Add(indicator);
                }
                return arguments.Length == 0 ? new Atom(PrivateName(indicator.Name)) : new Compound(PrivateName(indicator.Name), arguments);
            }
            foreach (var position in Expansion.GoalArguments(indicator))
            {
                arguments[position] = Rename(arguments[position]);
            }
            return arguments.Length == 0 ? goal : new Compound(indicator.Name, arguments);
        }
    }
}
