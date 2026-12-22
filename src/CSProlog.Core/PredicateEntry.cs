using System.Collections.Immutable;

namespace CSProlog;

/// <summary>
/// What the engine knows about one predicate.
/// </summary>
internal abstract class PredicateEntry
{
    // A library predicate, such as append/3, is replaced when user code adds its own clauses for it.
    public bool IsLibrary { get; init; }
}

/// <summary>
/// A control construct, such as <c>,/2</c> or <c>!/0</c>, that the machine runs by itself.
/// </summary>
internal sealed class ControlConstruct : PredicateEntry;

/// <summary>
/// A predicate written in C# that succeeds at most once.
/// </summary>
internal sealed class DeterministicBuiltin(DeterministicPredicate predicate) : PredicateEntry
{
    public DeterministicPredicate Predicate { get; } = predicate;
}

/// <summary>
/// A predicate written in C# that can succeed many times.
/// </summary>
internal sealed class NondeterministicBuiltin(NondeterministicPredicate predicate) : PredicateEntry
{
    public NondeterministicPredicate Predicate { get; } = predicate;
}

/// <summary>
/// A predicate defined by clauses.
/// </summary>
internal sealed class UserPredicate : PredicateEntry
{
    // Only predicate_property/2 asks. The engine lets every predicate of the user's change.
    public bool IsDynamic { get; set; }

    // Immutable, so a running call keeps the set of clauses it started with (the logical update view).
    public ImmutableList<Clause> Clauses { get; set; } = [];
}

/// <summary>
/// A predicate of the library, written in Prolog. Its clauses do not change, so all engines share them.
/// </summary>
internal sealed class LibraryPredicate : PredicateEntry
{
    public LibraryPredicate(string name, ImmutableList<Clause> clauses)
    {
        this.Name = name;
        this.Clauses = clauses;
        this.IsLibrary = true;
    }

    // The private name, which the heads of the clauses have. A program calls the predicate by its public name.
    public string Name { get; }

    public ImmutableList<Clause> Clauses { get; }
}

/// <summary>
/// A predicate written in C# that gives a goal to run in its place.
/// </summary>
internal sealed class ExpandingBuiltin(ExpandingPredicate predicate) : PredicateEntry
{
    public ExpandingPredicate Predicate { get; } = predicate;
}
