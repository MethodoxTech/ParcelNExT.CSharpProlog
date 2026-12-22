namespace CSProlog.Syntax.Test;

// Terms nested very deep, which once overflowed the stack and ended the process, and terms that contain themselves, which once never came back.
public class DeepTermTest
{
    private const string Program = """
        nest(0, z) :- !.
        nest(N, s(T)) :- M is N - 1, nest(M, T).
        left(0, 0) :- !.
        left(N, S + 1) :- M is N - 1, left(M, S).
        """;

    private static PrologEngine CreateEngine()
    {
        var engine = new PrologEngine();
        engine.SetOutput(TextWriter.Null);
        engine.Consult(Program);
        return engine;
    }

    // left/2 makes 0+1+1+1..., which is deep on its first argument, where a loop over the last argument does not help.
    [TestCase("left(100000, T), T == T")]
    [TestCase("left(100000, T), copy_term(T, U), T == U, T = U, compare(O, T, U), O == (=)")]
    [TestCase("left(100000, T), assertz(kept(T)), kept(U), T == U")]
    [TestCase("left(100000, T), findall(T, true, [U]), T =@= U, ground(U), term_variables(U, [])")]
    [TestCase("left(100000, T), X is T, X == 100000")]
    [TestCase("left(100000, T), write(T), writeq(T), print(T)")]
    [TestCase("left(100000, T), term_to_atom(T, A), term_to_atom(U, A), T == U")]
    [TestCase("nest(100000, T), copy_term(T, U), T == U, term_to_atom(T, A), term_to_atom(V, A), T == V")]
    [TestCase("nest(100000, T), catch(throw(T), U, true), T == U")]
    [TestCase("left(100000, T), subsumes_term(_, T), acyclic_term(T), msort([T, T], [_, _]), sort([T, T], [_])")]
    public void ADeepTerm_IsLikeAnyOther(string goal) => CreateEngine().Solve(goal).Any().Is(true);

    [Test]
    public void ADeepTerm_IsAnAnswerThatCanBeUsed()
    {
        var first = CreateEngine().Solve("left(100000, T).").Single()["T"];
        var second = CreateEngine().Solve("left(100000, T).").Single()["T"];
        first.Equals(second).Is(true);
        first.GetHashCode().Is(second.GetHashCode());
        first.ToString().Length.Is(second.ToString().Length);
    }

    [TestCase("X = f(X), Y = f(Y), X = Y")]
    [TestCase("X = f(X), Y = f(Y), X == Y, compare(O, X, Y), O == (=)")]
    [TestCase("X = f(X, a), Y = f(Y, b), X \\== Y, X \\= Y")]
    [TestCase("X = [a|X], Y = [a|Y], X = Y")]
    [TestCase("X = [a|X], Y = [a, a|Y], X = Y, X == Y")]
    [TestCase("X = [a|X], Y = [a, b|Y], X \\= Y")]
    [TestCase("L = [a|L], \\+ is_list(L), catch(length(L, _), error(type_error(_, _), _), true)")]
    [TestCase("L = [a, b, c|L], catch(msort(L, _), error(type_error(_, _), _), true)")]
    [TestCase("L = [a, b, c|T], T = [d, e|T], catch(atomic_list_concat(L, _), error(type_error(_, _), _), true)")]
    [TestCase("X = f(X), catch(copy_term(X, _), error(type_error(acyclic_term, _), _), true)")]
    public void ACyclicTerm_IsWorkedWithOrRefused(string goal)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        CreateEngine().Solve(goal, stop.Token).Any().Is(true);
    }

    [Test]
    public void ACyclicAnswer_IsShownAsTheEquationItIs()
    {
        CreateEngine().Solve("X = f(X, a), L = [b|L].").Single().ToString().Is("X = f(X,a), L = [b|L]");
    }

    // Looking for something in a list without an end does not end, but it can be stopped.
    [TestCase("L = [a|L], memberchk(b, L)")]
    [TestCase("L = [a|L], member(b, L)")]
    [TestCase("L = [a|L], flatten(L, _)")]
    [TestCase("between(1, inf, X), X < 0")]
    public void AnEndlessSearch_CanBeStopped(string goal)
    {
        using var stop = new CancellationTokenSource(200);
        Assert.Catch<OperationCanceledException>(() => CreateEngine().Solve(goal, stop.Token).Any());
    }

    // A clause whose first argument cannot match leaves no choice behind, so a program that walks a list is done when it is done.
    [Test]
    public void ClausesThatCannotMatch_LeaveNoChoice()
    {
        var engine = CreateEngine();
        engine.Consult("""
            len([], 0).
            len([_|T], N) :- len(T, M), N is M + 1.
            color(red, 1). color(green, 2). color(blue, 3). color(green, 4).
            """);
        using var answers = engine.Solve("len([a, b, c], N).").GetEnumerator();
        answers.MoveNext().Is(true);
        answers.Current["N"].Is(new Integer(3));
        answers.MoveNext().Is(false);
        engine.Solve("color(green, X).").Select(s => s["X"].ToString()).Is("2", "4");
        engine.Solve("color(X, Y).").Count().Is(4);
        engine.Solve("color(pink, X).").Count().Is(0);
        engine.Solve("len(L, 2), !.").Single()["L"].IsInstanceOf<Compound>();
    }
}
