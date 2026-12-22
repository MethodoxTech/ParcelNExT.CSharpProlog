using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// The pairs of compound terms already met while two terms are walked together. Meeting a pair again means that both terms are cyclic,
/// and that this pair is already being looked at, so there is nothing more to find in it.
/// </summary>
/// <remarks>
/// Remembering every pair would cost more than the walk does, and few terms are cyclic, so it starts only when a walk has gone on for long.
/// A term has finitely many compounds, so from then on the walk ends. It is a struct, so that a short walk makes no object for it.
/// </remarks>
internal struct TermPairs
{
    private const int StepsBeforeRemembering = 4096;

    private HashSet<(Compound Left, Compound Right)>? met;
    private int steps;

    // False when the pair was met before.
    public bool Add(Compound left, Compound right)
    {
        if (this.met is null)
        {
            if (++this.steps < StepsBeforeRemembering)
            {
                return true;
            }
            this.met = new(ByIdentity.Instance);
        }
        return this.met.Add((left, right));
    }

    private sealed class ByIdentity : IEqualityComparer<(Compound Left, Compound Right)>
    {
        public static ByIdentity Instance { get; } = new();

        public bool Equals((Compound Left, Compound Right) x, (Compound Left, Compound Right) y)
            => ReferenceEquals(x.Left, y.Left) && ReferenceEquals(x.Right, y.Right);

        public int GetHashCode((Compound Left, Compound Right) pair)
            => HashCode.Combine(RuntimeHelpers.GetHashCode(pair.Left), RuntimeHelpers.GetHashCode(pair.Right));
    }
}
