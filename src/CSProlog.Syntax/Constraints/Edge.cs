using System.Globalization;
using System.Numerics;

namespace CSProlog;

/// <summary>
/// An integer of any size, or one of the two ends that no integer reaches, <c>inf</c> below and <c>sup</c> above.
/// </summary>
internal readonly struct Edge : IComparable<Edge>, IEquatable<Edge>
{
    // -1 for inf, 1 for sup, and 0 for an integer.
    private readonly int side;
    private readonly BigInteger value;

    private Edge(int side, BigInteger value)
    {
        this.side = side;
        this.value = value;
    }

    public static Edge Inf { get; } = new(-1, default);

    public static Edge Sup { get; } = new(1, default);

    public static Edge Zero => default;

    public static implicit operator Edge(BigInteger value) => new(0, value);

    public static implicit operator Edge(long value) => new(0, value);

    public bool IsFinite => this.side == 0;

    public BigInteger Value => this.side == 0 ? this.value : throw new InvalidOperationException("The edge is not an integer.");

    public int Sign => this.side != 0 ? this.side : this.value.Sign;

    public int CompareTo(Edge other) => this.side != other.side ? this.side.CompareTo(other.side) : this.side != 0 ? 0 : this.value.CompareTo(other.value);

    public bool Equals(Edge other) => this.CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is Edge other && this.Equals(other);

    public override int GetHashCode() => HashCode.Combine(this.side, this.value);

    public static bool operator ==(Edge left, Edge right) => left.CompareTo(right) == 0;

    public static bool operator !=(Edge left, Edge right) => left.CompareTo(right) != 0;

    public static bool operator <(Edge left, Edge right) => left.CompareTo(right) < 0;

    public static bool operator >(Edge left, Edge right) => left.CompareTo(right) > 0;

    public static bool operator <=(Edge left, Edge right) => left.CompareTo(right) <= 0;

    public static bool operator >=(Edge left, Edge right) => left.CompareTo(right) >= 0;

    // Never asked to add inf and sup.
    public static Edge operator +(Edge left, Edge right) => left.side == 0 && right.side == 0 ? new(0, left.value + right.value) : left.side != 0 ? left : right;

    public static Edge operator -(Edge edge) => edge.side == 0 ? new(0, -edge.value) : new(-edge.side, default);

    public static Edge operator -(Edge left, Edge right) => left + -right;

    // Nothing times anything is nothing, however large: what an end stands for is always an integer.
    public static Edge operator *(Edge left, Edge right)
        => left.side == 0 && right.side == 0 ? new(0, left.value * right.value)
        : (left.Sign * right.Sign) switch { 0 => Zero, < 0 => Inf, _ => Sup };

    public static Edge Min(Edge left, Edge right) => left <= right ? left : right;

    public static Edge Max(Edge left, Edge right) => left >= right ? left : right;

    // The largest integer that is not above the quotient, and the smallest that is not below it. The divisor is not 0.
    public Edge FloorDivide(BigInteger divisor) => this.side != 0 ? divisor.Sign > 0 ? this : -this : Arithmetic.FloorDivide(this.value, divisor);

    public Edge CeilingDivide(BigInteger divisor) => this.side != 0 ? divisor.Sign > 0 ? this : -this : -Arithmetic.FloorDivide(-this.value, divisor);

    public Term ToTerm() => this.side == 0 ? new Integer(this.value) : new Atom(this.side < 0 ? "inf" : "sup");

    public override string ToString() => this.side == 0 ? this.value.ToString(CultureInfo.InvariantCulture) : this.side < 0 ? "inf" : "sup";
}
