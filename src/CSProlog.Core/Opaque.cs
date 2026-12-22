using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// Data of the engine's own inside a term, such as the domain of a constrained variable. It is a constant to every predicate, and is the same as nothing but itself.
/// </summary>
internal sealed class Opaque(object value) : Term
{
    // It must not change, since backtracking brings back the term that holds it and not what was in it.
    public object Value { get; } = value;

    public override bool Equals(Term? other) => other is Opaque opaque && ReferenceEquals(this.Value, opaque.Value);

    public override int GetHashCode() => RuntimeHelpers.GetHashCode(this.Value);

    public override string ToString() => $"<{this.Value.GetType().Name}>";
}
