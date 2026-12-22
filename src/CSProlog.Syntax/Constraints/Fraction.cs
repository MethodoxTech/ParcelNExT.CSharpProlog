using System.Numerics;

namespace CSProlog;

/// <summary>
/// A rational number in lowest terms, to calculate with.
/// </summary>
internal readonly struct Fraction : IEquatable<Fraction>, IComparable<Fraction>
{
    private readonly BigInteger denominator;

    private Fraction(BigInteger numerator, BigInteger denominator) => (this.Numerator, this.denominator) = (numerator, denominator);

    public static Fraction Zero => default;

    public static Fraction One => new(BigInteger.One, BigInteger.One);

    public BigInteger Numerator { get; }

    // At least 1. The default value of the type is 0 too.
    public BigInteger Denominator => this.denominator.IsZero ? BigInteger.One : this.denominator;

    public bool IsZero => this.Numerator.IsZero;

    public bool IsOne => this.Numerator.IsOne && this.Denominator.IsOne;

    public bool IsInteger => this.Denominator.IsOne;

    public int Sign => this.Numerator.Sign;

    public static implicit operator Fraction(int value) => new(value, BigInteger.One);

    public static implicit operator Fraction(BigInteger value) => new(value, BigInteger.One);

    public static Fraction operator +(Fraction x, Fraction y) => x.IsZero ? y : y.IsZero ? x
        : x.IsInteger && y.IsInteger ? new(x.Numerator + y.Numerator, BigInteger.One)
        : Of((x.Numerator * y.Denominator) + (y.Numerator * x.Denominator), x.Denominator * y.Denominator);

    public static Fraction operator -(Fraction x) => new(-x.Numerator, x.Denominator);

    public static Fraction operator -(Fraction x, Fraction y) => x + -y;

    public static Fraction operator *(Fraction x, Fraction y) => x.IsZero || y.IsZero ? Zero
        : x.IsInteger && y.IsInteger ? new(x.Numerator * y.Numerator, BigInteger.One)
        : Of(x.Numerator * y.Numerator, x.Denominator * y.Denominator);

    public static Fraction operator /(Fraction x, Fraction y) => Of(x.Numerator * y.Denominator, x.Denominator * y.Numerator);

    public static bool operator <(Fraction x, Fraction y) => x.CompareTo(y) < 0;

    public static bool operator >(Fraction x, Fraction y) => x.CompareTo(y) > 0;

    public static bool operator <=(Fraction x, Fraction y) => x.CompareTo(y) <= 0;

    public static bool operator >=(Fraction x, Fraction y) => x.CompareTo(y) >= 0;

    public static bool operator ==(Fraction x, Fraction y) => x.Equals(y);

    public static bool operator !=(Fraction x, Fraction y) => !x.Equals(y);

    public static Fraction Of(BigInteger numerator, BigInteger denominator)
    {
        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        if (denominator.Sign < 0)
        {
            divisor = -divisor;
        }
        return divisor.IsOne ? new(numerator, denominator) : new(numerator / divisor, denominator / divisor);
    }

    public static Fraction Of(Number number) => number.ToFraction() is var (numerator, denominator) ? Of(numerator, denominator) : default;

    public static Fraction Abs(Fraction value) => value.Sign < 0 ? -value : value;

    public BigInteger Floor() => Arithmetic.FloorDivide(this.Numerator, this.Denominator);

    public Number ToNumber() => Number.OfFraction(this.Numerator, this.Denominator);

    // The number with a power as this one, or null when there is no rational one. Of the two of an even power it gives the positive one.
    public Fraction? Root(int degree)
    {
        if (this.Sign < 0 && degree % 2 == 0)
        {
            return null;
        }
        var root = new Fraction(Arithmetic.IntegerRoot(this.Numerator, degree), Arithmetic.IntegerRoot(this.Denominator, degree));
        return BigInteger.Pow(root.Numerator, degree) == this.Numerator && BigInteger.Pow(root.Denominator, degree) == this.Denominator ? root : null;
    }

    public Fraction Power(int exponent) => exponent >= 0
        ? new(BigInteger.Pow(this.Numerator, exponent), BigInteger.Pow(this.Denominator, exponent))
        : Of(BigInteger.Pow(this.Denominator, -exponent), BigInteger.Pow(this.Numerator, -exponent));

    public int CompareTo(Fraction other) => this.IsInteger && other.IsInteger
        ? this.Numerator.CompareTo(other.Numerator)
        : (this.Numerator * other.Denominator).CompareTo(other.Numerator * this.Denominator);

    public bool Equals(Fraction other) => this.Numerator == other.Numerator && this.Denominator == other.Denominator;

    public override bool Equals(object? obj) => obj is Fraction other && this.Equals(other);

    public override int GetHashCode() => HashCode.Combine(this.Numerator, this.Denominator);

    public override string ToString() => this.ToNumber().ToTerm().ToString()!;
}
