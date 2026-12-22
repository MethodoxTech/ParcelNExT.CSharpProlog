namespace CSProlog;

/// <summary>
/// A Prolog variable. Two variables are the same only when they are the same instance.
/// </summary>
public sealed class Var : Term
{
    /// <summary>
    /// Initializes a new variable with the given name.
    /// </summary>
    /// <param name="name">The name of the variable, used only for display. It must start with an uppercase letter or an underscore.</param>
    public Var(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsValidName(name))
        {
            throw new ArgumentException($"'{name}' is not a valid variable name. It must start with an uppercase letter or an underscore, followed by letters, digits, or underscores.", nameof(name));
        }
        this.Name = name;
    }

    private Var(string name, long serial)
    {
        this.Name = name;
        this.Serial = serial;
    }

    /// <summary>
    /// Gets the name of the variable.
    /// </summary>
    public string Name { get; }

    // What the variable is bound to in the query that made it. A query works on variables of its own only, and copies the ones it is given,
    // so no two queries see each other's values. Nothing outside a running query looks at this.
    internal Term? Value;

    // The attributes that put_attr/3 gave it, while it is unbound.
    internal Attribute? Attributes;

    // The age of the variable in its query: a later one has a larger number. 0 means that it is not known, as for a variable of a term that was just read.
    internal long Serial;

    internal static Var CreateFresh(Var original, long serial) => new(original.Name, serial);

    internal static Var Create(long serial) => new("_", serial);

    /// <inheritdoc/>
    public override bool Equals(Term? other) => ReferenceEquals(this, other);

    /// <inheritdoc/>
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    /// <inheritdoc/>
    public override string ToString() => this.Name;

    // Only ASCII letters for now; the Prolog parser will define the final rule.
    private static bool IsValidName(string name)
    {
        if (name.Length == 0 || !(char.IsAsciiLetterUpper(name[0]) || name[0] == '_'))
        {
            return false;
        }
        foreach (var c in name.AsSpan(1))
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c == '_'))
            {
                return false;
            }
        }
        return true;
    }
}

/// <summary>
/// One attribute of a variable, and the ones after it. A change makes a new list, so that backtracking can bring the old one back.
/// </summary>
internal sealed record Attribute(string Module, Term Value, Attribute? Next)
{
    public static Term? Find(Attribute? list, string module)
    {
        for (var attribute = list; attribute is not null; attribute = attribute.Next)
        {
            if (attribute.Module == module)
            {
                return attribute.Value;
            }
        }
        return null;
    }

    // Changes the attribute in its place, adds it at the end, or takes it out when the value is null.
    public static Attribute? With(Attribute? list, string module, Term? value)
        => list is null ? value is null ? null : new(module, value, null)
        : list.Module == module ? value is null ? list.Next : new(module, value, list.Next)
        : list with { Next = With(list.Next, module, value) };
}
