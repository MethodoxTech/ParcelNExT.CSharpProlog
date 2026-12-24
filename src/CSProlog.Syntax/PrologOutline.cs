namespace CSProlog;

/// <summary>
/// What a program says of itself, read without running any of it.
/// </summary>
public sealed class PrologOutline
{
    private readonly PrologEngine engine;

    internal PrologOutline(PrologEngine engine, IReadOnlyList<PrologDefinition> definitions, IReadOnlyList<PrologComment> comments, IReadOnlyList<PrologMissingLibrary> missing)
        => (this.engine, this.Definitions, this.Comments, this.Missing) = (engine, definitions, comments, missing);

    /// <summary>
    /// Gets the predicates that the program has clauses for or declares with <c>dynamic/1</c>, in the order of their first clauses.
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
}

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
