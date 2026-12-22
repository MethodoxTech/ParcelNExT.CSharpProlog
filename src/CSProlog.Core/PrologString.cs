namespace CSProlog;

/// <summary>
/// A Prolog string, such as <c>"Hello"</c>: text that is not a name, unlike an <see cref="Atom"/>, and not a list.
/// </summary>
public sealed class PrologString : Term
{
    /// <summary>
    /// Initializes a new string with the given text.
    /// </summary>
    /// <param name="text">The text.</param>
    public PrologString(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        this.Text = text;
    }

    /// <summary>
    /// Gets the text of the string.
    /// </summary>
    public string Text { get; }

    /// <inheritdoc/>
    public override bool Equals(Term? other) => other is PrologString text && string.Equals(this.Text, text.Text, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(typeof(PrologString), this.Text);

    /// <inheritdoc/>
    public override string ToString() => TermFormatter.FormatString(this.Text);
}
