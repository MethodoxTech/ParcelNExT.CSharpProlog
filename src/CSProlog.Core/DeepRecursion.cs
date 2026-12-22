using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// Lets work on a term go as deep as the term does. A term nested 100,000 deep is ordinary in Prolog, and following it
/// with C# calls would overflow the stack, which ends the whole process and cannot be caught.
/// </summary>
/// <remarks>
/// A method that calls itself for a part of a term asks <see cref="HasRoom"/> first. When the stack is nearly used up,
/// <see cref="Continue{TState, T}"/> goes on with the same work on a new thread, whose stack is empty, while this one waits.
/// </remarks>
internal static class DeepRecursion
{
    // Each step has a stack to itself, and holds tens of thousands of levels, so a term this deep has not been seen.
    private const int MaxSteps = 1024;

    private static readonly AsyncLocal<int> steps = new();

    public static bool HasRoom() => RuntimeHelpers.TryEnsureSufficientExecutionStack();

    // The work gets what it needs as "state" and is a static lambda. One that captured it would cost an object on every call of the method
    // around it, also when there is room.
    public static T Continue<TState, T>(TState state, Func<TState, T> work)
    {
        // A browser has one thread, so there the term is too deep, which Prolog can catch.
        if (OperatingSystem.IsBrowser() || steps.Value >= MaxSteps)
        {
            throw PrologErrors.ResourceError("stack");
        }
        steps.Value++;
        try
        {
            return Task.Factory.StartNew(() => work(state), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).GetAwaiter().GetResult();
        }
        finally
        {
            steps.Value--;
        }
    }

    public static void Continue<TState>(TState state, Action<TState> work) => Continue((state, work), static pair =>
    {
        pair.work(pair.state);
        return true;
    });
}
