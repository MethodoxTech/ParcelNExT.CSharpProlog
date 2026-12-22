namespace CSProlog;

/// <summary>
/// The exception that carries a Prolog error term, such as <c>error(type_error(atom, 123), _)</c>.
/// </summary>
public class PrologException : Exception
{
    /// <summary>
    /// Initializes a new exception with the given Prolog error term.
    /// </summary>
    /// <param name="errorTerm">The Prolog error term.</param>
    public PrologException(Term errorTerm)
        : base(errorTerm?.ToString())
    {
        ArgumentNullException.ThrowIfNull(errorTerm);
        this.ErrorTerm = errorTerm;
    }

    /// <summary>
    /// Gets the Prolog error term.
    /// </summary>
    public Term ErrorTerm { get; private set; }

    // Set for an error that a builtin predicate raised itself, whose second argument is free for the engine to fill in.
    // An error made by throw/1 is the program's own, and stays as it was thrown.
    internal bool IsOfTheEngine { get; init; }

    // The error with the values that its variables had when nothing caught it. They are gone after the query.
    internal void Settle(Term errorTerm) => this.ErrorTerm = errorTerm;

    // Says which predicate the error came from, as SWI-Prolog does: error(type_error(evaluable, foo/0), context(is/2, _)).
    internal void AddContext(PredicateIndicator indicator)
    {
        if (this.IsOfTheEngine && this.ErrorTerm is Compound { Name: "error", ArgumentSpan.Length: 2 } error && error.ArgumentSpan[1] is Var)
        {
            this.ErrorTerm = new Compound("error", error.ArgumentSpan[0], new Compound("context", indicator.ToTerm(), new Var("_")));
        }
    }
}
