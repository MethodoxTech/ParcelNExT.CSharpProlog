using System.Globalization;
using System.Numerics;

namespace CSProlog;

/// <summary>
/// A Prolog rational number that is not an integer, such as 1r3. It is always in lowest terms, with a denominator of at least 2, so that numbers of the same value are the same term.
/// </summary>
public sealed class Rational : Term
{
    private Rational(BigInteger numerator, BigInteger denominator) => (this.Numerator, this.Denominator) = (numerator, denominator);

    /// <summary>
    /// Gets the integer above the line, which has the sign of the number.
    /// </summary>
    public BigInteger Numerator { get; }

    /// <summary>
    /// Gets the integer below the line, which is at least 2.
    /// </summary>
    public BigInteger Denominator { get; }

    /// <summary>
    /// Divides two integers exactly.
    /// </summary>
    /// <param name="numerator">The integer to divide.</param>
    /// <param name="denominator">What to divide it by.</param>
    /// <returns>An <see cref="Integer"/> when the division leaves nothing over, and otherwise a <see cref="Rational"/> in lowest terms.</returns>
    /// <exception cref="DivideByZeroException">The denominator is zero.</exception>
    public static Term Of(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException();
        }
        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        if (denominator.Sign < 0)
        {
            divisor = -divisor;
        }
        (numerator, denominator) = divisor.IsOne ? (numerator, denominator) : (numerator / divisor, denominator / divisor);
        return denominator.IsOne ? new Integer(numerator) : new Rational(numerator, denominator);
    }

    /// <inheritdoc/>
    public override bool Equals(Term? other) => other is Rational rational && this.Numerator == rational.Numerator && this.Denominator == rational.Denominator;

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(typeof(Rational), this.Numerator, this.Denominator);

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{this.Numerator}r{this.Denominator}");
}
