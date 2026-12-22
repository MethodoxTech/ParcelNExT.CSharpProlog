namespace CSProlog;

/// <summary>
/// A Prolog floating point number. Arithmetic gives an error where the result would not be a finite number, so inf and nan come only from
/// the constants of those names and from .NET code.
/// </summary>
public sealed class Float : Term
{
    /// <summary>
    /// Initializes a new float with the given value.
    /// </summary>
    /// <param name="value">The value of the float.</param>
    public Float(double value) => this.Value = value;

    /// <summary>
    /// Gets the value of the float.
    /// </summary>
    public double Value { get; }

    // 0.0 and -0.0 are different terms, as in the standard order.
    /// <inheritdoc/>
    public override bool Equals(Term? other) => other is Float number && BitConverter.DoubleToInt64Bits(this.Value) == BitConverter.DoubleToInt64Bits(number.Value);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(typeof(Float), BitConverter.DoubleToInt64Bits(this.Value));

    /// <inheritdoc/>
    public override string ToString() => TermFormatter.FormatFloat(this.Value);
}
