namespace CSProlog;

/// <summary>
/// What a program says of itself, read without running any of it.
/// </summary>
public sealed class PrologOutline
{
    private readonly PrologEngine engine;

    // Every predicate that the program can have clauses for, or null when only running it can say.
    private readonly HashSet<PredicateIndicator>? predicates;

    internal PrologOutline(PrologEngine engine, IReadOnlyList<PrologDefinition> definitions, IReadOnlyList<PrologComment> comments, IReadOnlyList<PrologMissingLibrary> missing, HashSet<PredicateIndicator>? predicates)
        => (this.engine, this.Definitions, this.Comments, this.Missing, this.predicates) = (engine, definitions, comments, missing, predicates);

    /// <summary>
    /// Gets the predicates that the program has clauses for or declares with <c>dynamic/1</c> or <c>multifile/1</c>, in the order of their first clauses.
    /// </summary>
    public IReadOnlyList<PrologDefinition> Definitions { get; }

    /// <summary>
    /// Gets the comments, in order.
    /// </summary>
    public IReadOnlyList<PrologComment> Comments { get; }

    /// <summary>
    /// Gets the libraries that the program asks for and that are not there.
    /// </summary>
    public IReadOnlyList<PrologMissingLibrary> Missing { get; }

    /// <summary>
    /// Reads one term, such as a query to the program, with the operators that the program defines. The final period can be left out.
    /// </summary>
    /// <param name="text">The text of the term.</param>
    /// <exception cref="PrologSyntaxException">The text cannot be read.</exception>
    public Term ReadTerm(string text)
    {
        lock (this.engine)
        {
            return this.engine.ReadTerm(text);
        }
    }

    /// <summary>
    /// Finds the predicates that a goal calls and that are nowhere: not in the program, not built in, and not in a library that the program asks for. Calling one is an <c>existence_error</c>.
    /// </summary>
    /// <param name="goal">The goal, such as a query to the program. The goals inside it, as in <c>\+ p(X)</c>, <c>findall(X, p(X), L)</c>, and <c>maplist(p, L)</c>, are looked at too.</param>
    /// <returns>Each predicate once, in the order they are called. Empty when the program makes predicates in a way that only running it can tell, such as with <c>term_expansion/2</c>.</returns>
    public IReadOnlyList<PrologPredicateName> FindUndefined(Term goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        if (this.predicates is null)
        {
            return [];
        }
        var found = new List<PrologPredicateName>();
        var pending = new Stack<(Term Goal, int Extra)>([(goal, 0)]);
        while (pending.TryPop(out var next))
        {
            if (next.Goal is not (Atom or Compound))
            {
                continue;
            }
            var written = PredicateIndicator.Of(next.Goal);
            var called = written with { Arity = written.Arity + next.Extra };
            if (!this.IsDefined(called) && !found.Contains(new(called.Name, called.Arity)))
            {
                found.Add(new(called.Name, called.Arity));
            }

            // Only what has all its arguments here can be looked into.
            if (next.Extra == 0 && next.Goal is Compound compound)
            {
                var inner = GoalsIn(compound).ToList();
                for (var i = inner.Count - 1; i >= 0; i--)
                {
                    pending.Push(inner[i]);
                }
            }
        }
        return found;
    }

    private bool IsDefined(PredicateIndicator called)
    {
        // Y ^ p(X, Y) in bagof/3 is no call of ^/2.
        if (called is ("^", 2))
        {
            return true;
        }
        lock (this.engine)
        {
            return this.predicates!.Contains(called) || this.engine.TryGetPredicate(called, out _);
        }
    }

    // The arguments of a goal that are goals, each with how many arguments it gets when it is called.
    private static IEnumerable<(Term Goal, int Extra)> GoalsIn(Compound goal)
    {
        var arguments = goal.Arguments;
        switch (goal.Name, arguments.Count)
        {
            case (":", 2):
                return [(arguments[1], 0)];
            case ("call" or "maplist", > 1):
                return Closure(arguments[0], arguments.Count - 1);
            case ("foldl", >= 4 and <= 7):
                return Closure(arguments[0], arguments.Count - 1);
            case ("include" or "exclude", 3) or ("partition", 4):
                return Closure(arguments[0], 1);
            case ("phrase", 2 or 3) when arguments[0] is Atom { Name: not (Atom.EmptyListName or "!") } or Compound { Name: not ("," or ";" or "|" or "->" or "\\+" or "{}" or "." or "call") }:
                return [(arguments[0], 2)];
            default:
                return Expansion.GoalArguments(new(goal.Name, arguments.Count)).Select(position => (arguments[position], 0));
        }

        // A lambda such as [X]>>p(X) has its goal inside, which gets the arguments that are left over when each of the variables has one.
        static IEnumerable<(Term, int)> Closure(Term closure, int extra)
        {
            if (closure is not Compound { Name: ">>", ArgumentSpan: [var parameters, var body] })
            {
                return closure is Compound { Name: "/" } ? [] : [(closure, extra)];
            }
            parameters = parameters is Compound { Name: "/", ArgumentSpan: [_, var own] } ? own : parameters;
            while (parameters is Compound { Name: ".", ArgumentSpan: [_, var rest] })
            {
                (parameters, extra) = (rest, extra - 1);
            }
            return [(body, Math.Max(0, extra))];
        }
    }
}

/// <summary>
/// The name of a predicate and how many arguments it has.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="Arity">The number of arguments.</param>
public sealed record PrologPredicateName(string Name, int Arity);

/// <summary>
/// A predicate that a program defines.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Arguments">What the program calls each of its arguments: the name of the variable that stands in its place in the first clause that has one there, or <see langword="null"/> when none has, as in a list of facts.</param>
/// <param name="Line">The line of its first clause, counted from 1.</param>
public sealed record PrologDefinition(string Name, IReadOnlyList<string?> Arguments, int Line);

/// <summary>
/// A comment in Prolog text.
/// </summary>
/// <param name="Text">The comment with its <c>%</c>, or its <c>/*</c> and <c>*/</c>, and without the end of the line.</param>
/// <param name="Line">The line it begins in, counted from 1.</param>
public sealed record PrologComment(string Text, int Line);

/// <summary>
/// A place where a variable is written in Prolog text.
/// </summary>
/// <param name="Name">The name of the variable, such as <c>Who</c>, or <c>_</c>.</param>
/// <param name="Start">Where the name begins, counted from 0.</param>
public sealed record PrologVariable(string Name, int Start);

/// <summary>
/// A library that a program asks for and that is not there.
/// </summary>
/// <param name="Name">The library as the program has it, such as <c>library(http/json)</c>.</param>
/// <param name="Line">The line it asks in, counted from 1.</param>
public sealed record PrologMissingLibrary(string Name, int Line);
