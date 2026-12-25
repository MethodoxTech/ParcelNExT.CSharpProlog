namespace CSProlog;

/// <summary>
/// Reads a program for <see cref="PrologSyntax.Outline"/>, without running any of it.
/// </summary>
internal sealed class OutlineReader
{
    private readonly PrologEngine engine = new();
    private readonly Dictionary<PredicateIndicator, (string?[] Arguments, int Line)> definitions = [];
    private readonly List<PrologMissingLibrary> missing = [];

    // The predicates that the program adds clauses to while it runs, and whether it can add others, which only running it can say.
    private readonly HashSet<PredicateIndicator> added = [];
    private bool canAddOthers;

    public PrologOutline Read(string text)
    {
        var comments = new List<PrologComment>();
        var reader = new PrologReader(text, SyntaxState.Of(this.engine), comments);
        while (reader.ReadClause() is { } term)
        {
            this.FindAdded(term);
            if (term is Compound { Name: ":-" or "?-", ArgumentSpan: [var directive] })
            {
                this.Direct(directive, reader.ClauseLine);
            }
            else if (HeadOf(term, out var isGrammar) is { } head)
            {
                this.Define(head, isGrammar, reader.ClauseLine);
            }
        }
        return new(this.engine, [.. this.definitions.Select(static definition => new PrologDefinition(definition.Key.Name, definition.Value.Arguments, definition.Value.Line))], comments, this.missing, this.canAddOthers ? null : [.. this.definitions.Keys, .. this.added]);
    }

    private void Direct(Term directive, int line)
    {
        switch (directive)
        {
            case Compound { Name: "op", ArgumentSpan.Length: 3 } or Compound { Name: "set_prolog_flag", ArgumentSpan.Length: 2 }:
                this.engine.Solve(directive).Any();
                break;
            case Compound { Name: "dynamic" or "multifile", ArgumentSpan: [var declared] }:
                this.Declare(declared, line);
                break;
            case Compound { Name: "use_module" or "ensure_loaded", ArgumentSpan: [var library, ..] } when !this.HasLibrary(library):
                this.missing.Add(new(this.engine.FormatTerm(library), line));
                break;
        }
    }

    private void FindAdded(Term clause)
    {
        var pending = new Stack<Term>([clause]);
        while (!this.canAddOthers && pending.TryPop(out var term))
        {
            switch (term)
            {
                case Compound { Name: "assertz" or "asserta" or "assert", ArgumentSpan: [var added] }:
                    if (HeadOf(added, out _) is (Atom or Compound) and var head)
                    {
                        this.added.Add(PredicateIndicator.Of(head));
                    }
                    else
                    {
                        this.canAddOthers = true;
                    }
                    break;
                case Compound { Name: "term_expansion", ArgumentSpan.Length: 2 or 4 } or Compound { Name: "consult" or "include" or "load_files" }:
                    this.canAddOthers = true;
                    break;
                case Compound compound:
                    foreach (var argument in compound.ArgumentSpan)
                    {
                        pending.Push(argument);
                    }
                    break;
            }
        }
    }

    // Loads the library, for its operators.
    private bool HasLibrary(Term library)
    {
        try
        {
            return this.engine.Solve(new Compound("use_module", library)).Any();
        }
        catch (PrologException)
        {
            return false;
        }
    }

    // dynamic a/1, b/2.   dynamic([a/1, b/2]).
    private void Declare(Term declared, int line)
    {
        switch (declared)
        {
            case Compound { Name: "," or ".", ArgumentSpan: [var first, var rest] }:
                this.Declare(first, line);
                this.Declare(rest, line);
                break;
            case Compound { Name: "/", ArgumentSpan: [Atom name, Integer arity] } when arity.Value >= 0 && arity.Value <= byte.MaxValue:
                this.definitions.TryAdd(new(name.Name, (int)arity.Value), (new string?[(int)arity.Value], line));
                break;
        }
    }

    // A rule of a grammar has two arguments more, for the text before it and after it.
    private void Define(Term head, bool isGrammar, int line)
    {
        var (name, arguments) = head switch
        {
            Atom atom => (atom.Name, []),
            Compound compound => (compound.Name, compound.Arguments),
            _ => (null, (IReadOnlyList<Term>)[]),
        };
        if (name is null)
        {
            // No clause, which only loading it can say.
            return;
        }
        var predicate = new PredicateIndicator(name, arguments.Count + (isGrammar ? 2 : 0));
        if (!this.definitions.TryGetValue(predicate, out var definition))
        {
            this.definitions.Add(predicate, definition = (new string?[predicate.Arity], line));
        }
        for (var i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] is Var { Name: [not '_', ..] } variable)
            {
                definition.Arguments[i] ??= variable.Name;
            }
        }
    }

    private static Term? HeadOf(Term clause, out bool isGrammar)
    {
        isGrammar = clause is Compound { Name: "-->", ArgumentSpan.Length: 2 };
        var head = clause switch
        {
            Compound { Name: ":-", ArgumentSpan: [var rule, _] } => rule,
            // Head, Guard => Body.   Head, Pushback --> Body.
            Compound { Name: "=>" or "-->", ArgumentSpan: [Compound { Name: ",", ArgumentSpan: [var guarded, _] }, _] } => guarded,
            Compound { Name: "=>" or "-->", ArgumentSpan: [var rule, _] } => rule,
            _ => clause,
        };
        while (head is Compound { Name: ":", ArgumentSpan: [Atom, var qualified] })
        {
            head = qualified;
        }
        return head;
    }
}
