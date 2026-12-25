namespace CSProlog;

/// <summary>
/// One solution of a query, which holds the values of the variables in the query.
/// </summary>
public sealed class Solution
{
    private readonly IReadOnlyDictionary<Var, Term> values;

    internal Solution(IReadOnlyDictionary<Var, Term> values, IReadOnlyList<Term> residue)
    {
        this.values = values;
        this.Residue = residue;
    }

    /// <summary>
    /// Gets the value of a variable in the query. An unbound variable gives a variable.
    /// </summary>
    /// <param name="variable">A variable that appears in the query.</param>
    public Term this[Var variable] => this.values[variable];

    /// <summary>
    /// Gets what the solution still depends on: goals such as <c>dif(X, a)</c> or <c>freeze(X, Goal)</c> that wait for a variable without a value.
    /// The solution holds for the values of the variable that these goals accept. It is empty for most solutions.
    /// The goal <c>undefined</c> marks a solution that is neither true nor false, because tabled rules come to it only through its own negation.
    /// </summary>
    public IReadOnlyList<Term> Residue { get; }
}
