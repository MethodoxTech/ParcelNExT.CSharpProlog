namespace CSProlog;

/// <summary>
/// Builtin predicates of the syntax package beyond ISO Prolog: formatted output, output as text, and terms from text.
/// They are library predicates, so a program that has its own version of one replaces it.
/// </summary>
internal static class OutputBuiltins
{
    // The libraries of SWI-Prolog whose predicates, or the everyday ones of them, every engine here has from the start.
    private static readonly HashSet<string> builtInLibraries =
        ["aggregate", "apply", "apply_macros", "arithmetic", "assoc", "debug", "error", "gensym", "lists", "option", "ordsets", "pairs", "random", "solution_sequences", "tabling", "yall"];

    // The libraries that an engine has once a program asks for them, since they bring operators that would change how other programs read.
    private static bool LoadLibrary(PrologEngine engine, string name)
    {
        switch (name)
        {
            case "clpfd":
                ClpfdLibrary.AddTo(engine);
                return true;
            case ClpqLibrary.Rationals or ClpqLibrary.Reals:
                ClpqLibrary.AddTo(engine, name);
                return true;
            default:
                return false;
        }
    }

    public static void Register(PrologEngine engine)
    {
        void Deterministic(string name, int arity, DeterministicPredicate predicate) => engine.DefineDeterministicPredicate(name, arity, predicate, library: true);

        Deterministic("format", 1, static (context, arguments) => Print(context, Format(context, arguments[0], new Atom(Atom.EmptyListName))));
        Deterministic("format", 2, static (context, arguments) => Print(context, Format(context, arguments[0], arguments[1])));
        Deterministic("format", 3, static (context, arguments) => context.Resolve(arguments[0]) is Compound sink
            ? UnifySink(context, sink, Format(context, arguments[1], arguments[2], column: 0))
            : IsOutput(context, arguments[0]) && Print(context, Format(context, arguments[1], arguments[2])));
        engine.DefineExpandingPredicate("with_output_to", 2, WithOutputTo, library: true);
        engine.DefineDeterministicPredicate("$captured", 1, static (context, arguments) =>
        {
            var text = context.GetState<SyntaxState>().EndCapture(context);
            return context.Resolve(arguments[0]) is Var || UnifySink(context, (Compound)context.Resolve(arguments[0]), text);
        });
        Deterministic("writeln", 1, static (context, arguments) => SyntaxBuiltins.Write(context, arguments[0], WriteOptions.Write) && NewLine(context));
        Deterministic("put_char", 1, static (context, arguments) => Print(context, Text.Require(context, arguments[0], lists: false)));

        // The same with a stream. There are no other streams than the output of the engine, which user_error stands for too.
        Deterministic("nl", 1, static (context, arguments) => IsOutput(context, arguments[0]) && NewLine(context));
        Deterministic("write", 2, static (context, arguments) => IsOutput(context, arguments[0]) && SyntaxBuiltins.Write(context, arguments[1], WriteOptions.Write));
        Deterministic("writeln", 2, static (context, arguments) => IsOutput(context, arguments[0]) && SyntaxBuiltins.Write(context, arguments[1], WriteOptions.Write) && NewLine(context));
        Deterministic("print", 2, static (context, arguments) => IsOutput(context, arguments[0]) && SyntaxBuiltins.Write(context, arguments[1], WriteOptions.Writeq));
        Deterministic("writeq", 2, static (context, arguments) => IsOutput(context, arguments[0]) && SyntaxBuiltins.Write(context, arguments[1], WriteOptions.Writeq));
        Deterministic("flush_output", 0, static (context, _) => Flush(context));
        Deterministic("flush_output", 1, static (context, arguments) => IsOutput(context, arguments[0]) && Flush(context));

        Deterministic("portray_clause", 1, static (context, arguments) =>
        {
            var clause = context.ResolveDeep(arguments[0]);
            var (head, body) = clause is Compound { Name: ":-", ArgumentSpan.Length: 2 } rule ? (rule.ArgumentSpan[0], rule.ArgumentSpan[1]) : (clause, new Atom("true"));
            return Print(context, SyntaxBuiltins.ClauseText(context.GetState<SyntaxState>(), head, body));
        });
        Deterministic("print_message", 2, PrintMessage);
        Deterministic("term_to_atom", 2, static (context, arguments) => TermAndText(context, arguments[0], arguments[1], static text => new Atom(text)));
        Deterministic("term_string", 2, static (context, arguments) => TermAndText(context, arguments[0], arguments[1], static text => new PrologString(text)));
        Deterministic("term_string", 3, static (context, arguments) => TermAndText(context, arguments[0], arguments[1], static text => new PrologString(text)));
        Deterministic("read_term_from_atom", 3, static (context, arguments) => context.Unify(arguments[1], Read(context, arguments[0]).Term));
        Deterministic("atom_to_term", 3, static (context, arguments) =>
        {
            var read = Read(context, arguments[0]);
            return context.Unify(arguments[1], read.Term)
                && context.Unify(arguments[2], ListShape.Build(read.Variables.Select(static pair => (Term)new Compound("=", new Atom(pair.Name), pair.Variable))));
        });

        // Declarations of programs written for SWI-Prolog, which mean nothing here. A module is loaded as if it were not one.
        foreach (var (name, arity) in new[] { ("module", 2), ("module_transparent", 1), ("meta_predicate", 1), ("public", 1), ("style_check", 1), ("set_stream", 2), ("garbage_collect", 0), ("license", 1) })
        {
            Deterministic(name, arity, static (_, _) => true);
        }
        Deterministic("use_module", 1, static (context, arguments) => UseModule(context, arguments[0]));
        Deterministic("use_module", 2, static (context, arguments) => UseModule(context, arguments[0]));
        Deterministic("ensure_loaded", 1, static (context, arguments) => UseModule(context, arguments[0]));
    }

    public static bool Print(PredicateContext context, string text)
    {
        context.GetState<SyntaxState>().TargetOf(context).Write(text);
        return true;
    }

    public static bool NewLine(PredicateContext context)
    {
        context.GetState<SyntaxState>().TargetOf(context).WriteLine();
        return true;
    }

    private static bool Flush(PredicateContext context)
    {
        context.GetState<SyntaxState>().TargetOf(context).Writer.Flush();
        return true;
    }

    // An argument that is not a list is the only argument, as in format("~w", hello).
    private static string Format(PredicateContext context, Term format, Term arguments, int? column = null)
    {
        var state = context.GetState<SyntaxState>();
        var shape = ListShape.Of(context, arguments);
        return new FormatText(context, state, column ?? state.TargetOf(context).Column)
            .Format(Text.Require(context, format), shape.IsProper ? shape.Items : [arguments]);
    }

    private static bool IsOutput(PredicateContext context, Term stream) => context.Resolve(stream) switch
    {
        Atom { Name: "user_output" or "user_error" or "current_output" } => true,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw new PrologException(new Compound("error", new Compound("existence_error", new Atom("stream"), context.ResolveDeep(other)), new Var("_"))) { IsOfTheEngine = true },
    };

    // atom(A), string(S), codes(Cs), codes(Cs, Rest), or chars(Cs).
    private static bool UnifySink(PredicateContext context, Compound sink, string text)
    {
        var value = (sink.Name, sink.ArgumentSpan.Length) switch
        {
            ("atom", 1) => new Atom(text),
            ("string", 1) => new PrologString(text),
            ("codes", 1) => Text.Codes(text),
            ("codes", 2) => ListShape.Build(text.EnumerateRunes().Select(static rune => (Term)new Integer(rune.Value)), sink.ArgumentSpan[1]),
            ("chars", 1) => Text.Chars(text),
            _ => throw PrologErrors.DomainError("output_sink", context.ResolveDeep(sink)),
        };
        return context.Unify(sink.ArgumentSpan[0], value);
    }

    // Runs the goal once with its output collected. However the goal ends, the collecting ends with it.
    private static Term WithOutputTo(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        if (context.Resolve(arguments[0]) is not Compound sink)
        {
            throw context.Resolve(arguments[0]) is Var ? PrologErrors.InstantiationError() : PrologErrors.DomainError("output_sink", context.ResolveDeep(arguments[0]));
        }
        context.GetState<SyntaxState>().BeginCapture(context);
        var error = new Var("Error");
        var drop = new Compound("$captured", new Var("_"));
        return new Compound(";",
            new Compound("->",
                new Compound("catch", arguments[1], error, new Compound(",", drop, new Compound("throw", error))),
                new Compound("$captured", sink)),
            new Compound(",", drop, new Atom("fail")));
    }

    private static bool PrintMessage(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var prefix = context.Resolve(arguments[0]) switch
        {
            Atom { Name: "error" } => "ERROR: ",
            Atom { Name: "warning" } => "Warning: ",
            Atom { Name: "informational" or "information" } => "% ",
            Atom { Name: "help" or "query" } => "",
            _ => null,
        };
        if (prefix is null)
        {
            return true;
        }
        var message = context.Resolve(arguments[1]) switch
        {
            Compound { Name: "format", ArgumentSpan.Length: 2 } format => Format(context, format.ArgumentSpan[0], format.ArgumentSpan[1], column: prefix.Length),
            PrologString text => text.Text,
            var other => new TermWriter(context.GetState<SyntaxState>().Operators, WriteOptions.Writeq, resolve: context.Resolve).Format(other),
        };
        return Print(context, prefix + message) && NewLine(context);
    }

    // Text that is known is read. Otherwise the term is written.
    private static bool TermAndText(PredicateContext context, Term term, Term text, Func<string, Term> make)
    {
        if (context.Resolve(text) is not Var)
        {
            return context.Unify(term, Read(context, text).Term);
        }
        if (context.Resolve(term) is Var)
        {
            throw PrologErrors.InstantiationError();
        }
        return context.Unify(text, make(new TermWriter(context.GetState<SyntaxState>().Operators, WriteOptions.Writeq, resolve: context.Resolve).Format(term)));
    }

    private static ReadResult Read(PredicateContext context, Term text) => new PrologReader(Text.Require(context, text), context.GetState<SyntaxState>()).ReadQuery();

    private static bool UseModule(PredicateContext context, Term module)
        => context.Resolve(module) is Compound { Name: "library", ArgumentSpan.Length: 1 } library && context.Resolve(library.ArgumentSpan[0]) is Atom name
            && (builtInLibraries.Contains(name.Name) || LoadLibrary(context.Engine, name.Name))
            ? true
            : throw new PrologException(new Compound("error", new Compound("existence_error", new Atom("source_sink"), context.ResolveDeep(module)), new Var("_"))) { IsOfTheEngine = true };
}
