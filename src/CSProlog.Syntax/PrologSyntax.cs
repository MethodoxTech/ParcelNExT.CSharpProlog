using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// Reads and writes Prolog text for a <see cref="PrologEngine"/>.
/// </summary>
public static class PrologSyntax
{
    /// <summary>
    /// Reads the clauses and directives in the Prolog text, and adds the clauses to the database.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="text">The Prolog text.</param>
    public static void Consult(this PrologEngine engine, string text)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(text);
        foreach (var goal in AddClauses(engine, text))
        {
            if (!engine.Solve(goal).Any())
            {
                throw DirectiveFailed(goal);
            }
        }
    }

    /// <summary>
    /// Reads the clauses and directives in the Prolog text, and adds the clauses to the database.
    /// The directives run as <see cref="SolveAsync(PrologEngine, string, CancellationToken)"/> runs a query, giving control back to the caller from time to time.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="text">The Prolog text.</param>
    /// <param name="cancellationToken">A token to stop a directive. The clauses read before it stay added.</param>
    public static Task ConsultAsync(this PrologEngine engine, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(text);
        return ConsultAsyncCore(engine, text, cancellationToken);
    }

    private static async Task ConsultAsyncCore(PrologEngine engine, string text, CancellationToken cancellationToken)
    {
        foreach (var goal in AddClauses(engine, text))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var solutions = engine.SolveAsync(goal, cancellationToken).GetAsyncEnumerator(cancellationToken);
            if (!await solutions.MoveNextAsync())
            {
                throw DirectiveFailed(goal);
            }
        }
    }

    // Adds the clauses, and yields the goal of each directive. The caller runs it before the rest is read, because it can change the operators.
    private static IEnumerable<Term> AddClauses(PrologEngine engine, string text)
    {
        var state = SyntaxState.Of(engine);
        var reader = new PrologReader(text, state);
        var initializations = new List<Term>();
        var expansion = new Expansion(engine);
        string? module = null;
        while (reader.ReadClause() is { } term)
        {
            if (term is Compound { Name: ":-", ArgumentSpan: [var condition] } && expansion.TryCondition(condition))
            {
                continue;
            }
            if (!expansion.IsReading)
            {
                continue;
            }
            foreach (var clause in expansion.ExpandTerm(term))
            {
                switch (clause)
                {
                    case Compound { Name: ":-" or "?-", ArgumentSpan.Length: 1 } directive:
                        if (directive.ArgumentSpan[0] is Compound { Name: "module", ArgumentSpan: [Atom name, _] })
                        {
                            module = name.Name;
                        }

                        // initialization(Goal, When) of SWI-Prolog says when. Here every one runs after the text is read.
                        if (directive.ArgumentSpan[0] is Compound { Name: "initialization", ArgumentSpan.Length: 1 or 2 } initialization)
                        {
                            initializations.Add(expansion.ExpandGoal(initialization.ArgumentSpan[0]));
                        }
                        else if (directive.ArgumentSpan[0] is Compound { Name: "table", ArgumentSpan.Length: 1 } declaration)
                        {
                            // The program can have a table/1 of its own, such as table(oak).
                            yield return declaration.Rename(TableBuiltins.DeclarePredicateName);
                        }
                        else
                        {
                            yield return expansion.ExpandGoal(directive.ArgumentSpan[0]);
                        }
                        break;
                    case Compound { Name: "-->", ArgumentSpan.Length: 2 } rule:
                        engine.AddClause(OfModule(expansion.ExpandClause(Dcg.TranslateRule(rule))));
                        break;
                    default:
                        engine.AddClause(OfModule(expansion.ExpandClause(clause)));
                        break;
                }
            }
        }
        expansion.End();
        foreach (var goal in initializations)
        {
            yield return goal;
        }

        // The hooks for the attributes of a module are its own, although all other predicates share one space of names.
        Term OfModule(Term clause) => module is null ? clause : new Compound(":", new Atom(module), clause);
    }

    private static PrologException DirectiveFailed(Term goal) => new(new Compound("directive_failed", goal));

    /// <summary>
    /// Reads a program without running any of it: which predicates it defines, what its comments say, and which libraries it asks for that are not there.
    /// </summary>
    /// <remarks>
    /// Of the directives, only those are carried out that say how the rest is to be read: operators, flags, and libraries that bring operators. Both parts of a conditional compilation are read, since which one counts is only known by running its condition.
    /// </remarks>
    /// <param name="text">The Prolog text.</param>
    /// <exception cref="PrologSyntaxException">The text cannot be read.</exception>
    public static PrologOutline Outline(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new OutlineReader().Read(text);
    }

    /// <summary>
    /// Finds every place where a variable is written, in order, and not what only looks like one in a comment or in quotes. It needs no operators, so it finds them in text that cannot be read as a term without the program that defines its operators.
    /// </summary>
    /// <param name="text">The Prolog text.</param>
    /// <exception cref="PrologSyntaxException">A part of the text is no Prolog at all, such as a quote that never ends.</exception>
    public static IReadOnlyList<PrologVariable> FindVariables(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var tokenizer = new Tokenizer(text);
        var variables = new List<PrologVariable>();
        while (tokenizer.Next() is { Kind: not TokenKind.EndOfText } token)
        {
            if (token.Kind == TokenKind.Variable)
            {
                variables.Add(new(token.Text, tokenizer.TokenStart));
            }
        }
        return variables;
    }

    /// <summary>
    /// Reads one term, using the operators of the engine. The final period can be left out.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="text">The text of the term, such as <c>f(X, "abc")</c>.</param>
    public static Term ReadTerm(this PrologEngine engine, string text) => ReadQuery(engine, text).Read.Term;

    /// <summary>
    /// Runs a query written as Prolog text, such as <c>mortal(Who).</c>, and returns its solutions one by one.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="query">The query text. The final period can be left out.</param>
    /// <param name="cancellationToken">A token to stop the query.</param>
    public static IEnumerable<TextSolution> Solve(this PrologEngine engine, string query, CancellationToken cancellationToken = default)
    {
        var (state, read) = ReadQuery(engine, query);
        return engine.Solve(read.Term, cancellationToken).Select(solution => new TextSolution(state.Operators, read.Variables, solution));
    }

    /// <summary>
    /// Runs a query written as Prolog text, giving control back to the caller from time to time.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="query">The query text. The final period can be left out.</param>
    /// <param name="cancellationToken">A token to stop the query.</param>
    public static IAsyncEnumerable<TextSolution> SolveAsync(this PrologEngine engine, string query, CancellationToken cancellationToken = default)
    {
        var (state, read) = ReadQuery(engine, query);
        return SolveAsyncCore(engine, state, read, cancellationToken);
    }

    /// <summary>
    /// Writes the term as Prolog text, using the operators of the engine.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="term">The term to write.</param>
    /// <param name="quoted">Whether to quote atoms where needed, as <c>writeq/1</c> does.</param>
    public static string FormatTerm(this PrologEngine engine, Term term, bool quoted = true)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(term);
        return new TermWriter(SyntaxState.Of(engine).Operators, quoted ? WriteOptions.Writeq : WriteOptions.Write).Format(term);
    }

    /// <summary>
    /// Sets where <c>write/1</c>, <c>nl/0</c>, and other output predicates of this engine write to.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="output">The writer to write to.</param>
    public static void SetOutput(this PrologEngine engine, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(output);
        SyntaxState.Of(engine).Output = output;
    }

    /// <summary>
    /// Sets what <c>label/1</c> and <c>labeling/2</c> of <c>library(clpfd)</c> hand a search over to when it turns out to be a hard one, such as a solver that learns from its mistakes.
    /// </summary>
    /// <param name="engine">The engine.</param>
    /// <param name="search">The search, or <see langword="null"/> to have the engine do all of it.</param>
    /// <param name="patience">After how many dead ends the engine lets the other search have a turn, and half of how many it takes after that for the next turn. Most searches are over long before that.</param>
    public static void SetFiniteDomainSearch(this PrologEngine engine, FiniteDomainSearch? search, int patience = 2000)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var state = SyntaxState.Of(engine);
        state.FiniteDomainSearch = search;
        state.SearchPatience = patience;
    }

    private static (SyntaxState State, ReadResult Read) ReadQuery(PrologEngine engine, string query)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(query);
        var state = SyntaxState.Of(engine);
        return (state, new PrologReader(query, state).ReadQuery());
    }

    private static async IAsyncEnumerable<TextSolution> SolveAsyncCore(PrologEngine engine, SyntaxState state, ReadResult read, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var solution in engine.SolveAsync(read.Term, cancellationToken))
        {
            yield return new TextSolution(state.Operators, read.Variables, solution);
        }
    }
}
