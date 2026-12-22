namespace CSProlog.Syntax.Test;

public class MachineTest
{
    private static string Log(string goal, string program = "", int answers = 20)
    {
        var engine = new PrologEngine();
        var output = new StringWriter();
        engine.SetOutput(output);
        engine.Consult(program);
        try
        {
            foreach (var answer in engine.Solve(goal).Take(answers))
            {
                output.Write($"<{answer}>");
            }
        }
        catch (PrologException exception)
        {
            output.Write($"!{engine.FormatTerm(exception.ErrorTerm)}");
        }
        return output.ToString();
    }

    // The cases of the manual: the goal is done, fails, is cut, throws, or is left before its end.
    [TestCase("setup_call_cleanup(write(s), write(g), write(c)), write(after)", "sgcafter<true>")]
    [TestCase("setup_call_cleanup(write(s), fail, write(c)) ; write(else)", "scelse<true>")]
    [TestCase("setup_call_cleanup(true, member(X, [1, 2, 3]), write(c)), write(X), X >= 2, !, write(after)", "12cafter<X = 2>")]
    [TestCase("setup_call_cleanup(true, member(X, [1, 2]), write(c)), write(X), fail", "1c2")]
    [TestCase("setup_call_cleanup(true, member(X, [1, 2]), write(c))", "<X = 1>c<X = 2>")]
    [TestCase("catch(setup_call_cleanup(true, (write(g), throw(oops)), write(c)), E, (write(caught(E))))", "gccaught(oops)<E = oops>")]
    [TestCase("setup_call_cleanup(true, throw(oops), write(c))", "c!oops")]
    [TestCase("setup_call_cleanup(fail, write(g), write(c)) ; write(no)", "no<true>")]
    [TestCase("setup_call_cleanup(member(X, [1, 2]), true, write(X))", "1<X = 1>")]
    [TestCase("setup_call_cleanup(true, true, fail)", "<true>")]
    [TestCase("setup_call_cleanup(true, true, (write(a) ; write(b))), fail", "a")]
    [TestCase("setup_call_cleanup(true, X = 1, write(X))", "1<X = 1>")]
    [TestCase("catch(setup_call_cleanup(true, true, throw(late)), E, true)", "<E = late>")]
    [TestCase("catch(setup_call_cleanup(true, throw(first), throw(second)), E, true)", "<E = first>")]
    [TestCase("call_cleanup(call_cleanup(repeat, write(inner)), write(outer)), !", "innerouter<true>")]
    [TestCase("(call_cleanup(repeat, write(c)) -> write(then) ; true)", "cthen<true>")]
    [TestCase("\\+ \\+ call_cleanup(repeat, write(c))", "c<true>")]
    [TestCase("once(call_cleanup(member(X, [1, 2]), write(X)))", "1<X = 1>")]
    [TestCase("call_cleanup(member(X, [1, 2]), Y = done), X == 2", "<X = 2, Y = done>")]
    public void Cleanup(string goal, string expected) => Log(goal).Is(expected);

    // A query that is given up, or stopped, cleans up too.
    [Test]
    public void Cleanup_AtTheEndOfTheQuery()
    {
        Log("call_cleanup(repeat, write(c))", answers: 2).Is("<true><true>c");
        var engine = new PrologEngine();
        var output = new StringWriter();
        engine.SetOutput(output);
        using var stop = new CancellationTokenSource(50);
        Assert.Catch<OperationCanceledException>(() => engine.Solve("call_cleanup((repeat, fail), write(c)).", stop.Token).Any());
        output.ToString().Is("c");
    }

    // A cleanup that never ends does not keep a stopped query from ending.
    [Test, CancelAfter(20000)]
    public void Cleanup_ThatNeverEnds_IsStoppedToo()
    {
        using var stop = new CancellationTokenSource(50);
        Assert.Catch<OperationCanceledException>(() => new PrologEngine().Solve("call_cleanup((repeat, fail), (repeat, fail)).", stop.Token).Any());
    }

    private const string Rules = """
        len([], N) => N = 0.
        len([_|T], N) => len(T, M), N is M + 1.
        size(X, S), integer(X), X > 100 => S = big.
        size(X, S), integer(X) => S = small.
        size(_, S) => S = unknown.
        only(a, X) => X = 1.
        guarded(X, Y), X > 0 => Y = positive.
        """;

    [TestCase("len([a, b], N)", "<N = 2>")]
    [TestCase("size(200, S)", "<S = big>")]
    [TestCase("size(5, S)", "<S = small>")]
    [TestCase("size(x, S)", "<S = unknown>")]
    [TestCase("len(L, N)", "!error(existence_error(matching_rule,len(_G1,_G2)),_G3)")]
    [TestCase("only(X, Y)", "!error(existence_error(matching_rule,only(_G1,_G2)),_G3)")]
    [TestCase("only(b, Y)", "!error(existence_error(matching_rule,only(b,_G1)),_G2)")]
    [TestCase("guarded(-1, Y)", "!error(existence_error(matching_rule,guarded(-1,_G1)),_G2)")]
    [TestCase("guarded(1, Y)", "<Y = positive>")]
    [TestCase("catch(only(b, _), error(E, _), true)", "<E = existence_error(matching_rule,only(b,_G1))>")]
    [TestCase("len([a], 5)", "")]
    public void Rules_CommitWhenTheyMatch(string goal, string expected) => Log(goal, Rules).Is(expected);

    [Test]
    public void Rules_AreListedAsTheyAreWritten()
        => Log("listing(size)", Rules).ReplaceLineEndings("\n").Is("size(A,B),integer(A),A>100 =>\n    B=big.\nsize(A,B),integer(A) =>\n    B=small.\nsize(_,A) =>\n    A=unknown.\n\n<true>");

    [TestCase("m:a(X)", "<X = 1>")]
    [TestCase("lists:append([1], [2], X)", "<X = [1,2]>")]
    [TestCase("m:(a(X), b(X))", "<X = 1>")]
    [TestCase("assertz(m:c(3)), c(X), m:c(Y)", "<X = 3, Y = 3>")]
    [TestCase("_:a(1)", "!error(instantiation_error,context((:)/2,_G1))")]
    public void AModuleName_IsAccepted(string goal, string expected) => Log(goal, ":- module(m, [a/1]). a(1). b(1). user:d(1).").Is(expected);

    // Nothing comes back for more when there is no more, so the next line of a program does not find itself in an old choice.
    [TestCase("append([1], [2], L)")]
    [TestCase("member(X, [1])")]
    [TestCase("nth0(1, [a, b], X)")]
    [TestCase("nth1(I, [a], X)")]
    [TestCase("length([a, b], N)")]
    [TestCase("length(L, 2)")]
    [TestCase("last([1, 2], X)")]
    [TestCase("select(X, [a], R)")]
    [TestCase("between(1, 1, X)")]
    [TestCase("between(1, 9, 5)")]
    [TestCase("arg(1, f(a), X)")]
    [TestCase("atom_concat(a, b, X)")]
    [TestCase("atom_concat(X, b, ab)")]
    [TestCase("atom_concat(X, Y, '')")]
    [TestCase("sub_atom(abc, 1, 1, _, X)")]
    [TestCase("sub_atom(abc, B, 1, 0, X)")]
    [TestCase("sub_atom(abcb, B, _, 0, b)")]
    [TestCase("sub_atom(abc, B, _, _, b)")]
    [TestCase("retract(once(X))")]
    [TestCase("clause(once(X), B)")]
    [TestCase("retract(many(2, X))")]
    [TestCase("many(X, c)")]
    [TestCase("bagof(X, member(X, [a]), L)")]
    [TestCase("char_type(a, alpha)")]
    public void TheLastAnswer_LeavesNoChoice(string goal)
    {
        var engine = new PrologEngine();
        engine.Consult(":- dynamic(once/1). :- dynamic(many/2). many(1, a). many(2, b). many(3, c). many(4, d). many(5, e). many(6, f). many(7, g). many(8, h). many(9, i). many(10, j)."
            .Replace("once", "single", StringComparison.Ordinal) + " single(1).");
        engine.Solve($"call_cleanup(({goal.Replace("once", "single", StringComparison.Ordinal)}), Done = yes), Done == yes.").Count().Is(1);
    }

    // The measure is what the engine holds while the query is still open, after many steps.
    [TestCase("count(#)")]
    [TestCase("count(#) ; true")]
    [TestCase("lists(#) ; true")]
    [TestCase("counter(#) ; true")]
    [TestCase("cuts(#) ; true")]
    [TestCase("compared(#) ; true")]
    [TestCase("caught(#) ; true")]
    [TestCase("waiting(#) ; true")]
    [TestCase("globals(#) ; true")]
    [TestCase("between(1, #, X), X >= #")]
    public void ALongLoop_HoldsNoMemory(string goal)
    {
        const string Program = """
            count(0) :- !.
            count(N) :- M is N - 1, count(M).
            lists(0) :- !.
            lists(N) :- append([a, b], [c], L), length(L, 3), nth1(1, L, a), member(c, L), atom_concat(a, b, _), M is N - 1, lists(M).
            :- dynamic(n/1).
            n(0).
            counter(0) :- !.
            counter(N) :- retract(n(C)), D is C + 1, assertz(n(D)), M is N - 1, counter(M).
            cuts(0) :- !.
            cuts(N) :- member(X, [1, 2, 3]), X >= 2, !, M is N - 1, cuts(M).
            compared(0) :- !.
            compared(N) :- X = f(A, B), compare(_, A, B), msort([B, A, X], _), M is N - 1, compared(M).
            caught(0) :- !.
            caught(N) :- catch(throw(ball), ball, true), catch(true, _, true), M is N - 1, caught(M).
            waiting(0) :- !.
            waiting(N) :- dif(X, a), freeze(X, true), X = b, M is N - 1, waiting(M).
            globals(0) :- !.
            globals(N) :- nb_setval(g, N), nb_getval(g, _), findall(Y, member(Y, [1, 2]), _), M is N - 1, globals(M).
            """;
        var engine = new PrologEngine();
        engine.Consult(Program);
        const int Steps = 20000;
        engine.Solve(goal.Replace("#", "100", StringComparison.Ordinal)).First();
        var before = GC.GetTotalMemory(true);
        using var answers = engine.Solve(goal.Replace("#", Steps.ToString(), StringComparison.Ordinal)).GetEnumerator();
        answers.MoveNext().Is(true);
        var held = GC.GetTotalMemory(true) - before;
        GC.KeepAlive(answers);
        Assert.That(held, Is.LessThan(Steps * 4), $"{held} bytes after {Steps} steps");
    }

    // The value of a variable is kept in the variable, so two queries about the same term must not see each other's.
    [Test]
    public void QueriesOnTheSameTerm_DoNotMeet()
    {
        var engine = new PrologEngine();
        var x = new Var("X");
        var query = new Compound("member", x, Term.CreateList(new Integer(1), new Integer(2), new Integer(3)));
        using var first = engine.Solve(query).GetEnumerator();
        using var second = engine.Solve(query).GetEnumerator();
        first.MoveNext().Is(true);
        first.MoveNext().Is(true);
        second.MoveNext().Is(true);
        first.Current[x].Is(new Integer(2));
        second.Current[x].Is(new Integer(1));
        Parallel.For(0, 50, _ => engine.Solve(query).Select(s => s[x].ToString()).Is("1", "2", "3"));
    }

    // A solution stays as it was when the query goes on, also where it has variables.
    [Test]
    public void ASolution_StaysAsItWas()
    {
        var engine = new PrologEngine();
        var solutions = engine.Solve("L = [A, B], member(A, [1, 2]).").ToList();
        solutions.Select(s => s.ToString()).Is("L = [1,B], A = 1", "L = [2,B], A = 2");
    }

    [Test]
    public void KeptGlobals_AreNotChangedByAQueryThatReadsThem()
    {
        var engine = new PrologEngine();
        engine.Solve("nb_setval(k, f(X, Y, X)).").Any().Is(true);
        engine.Solve("nb_getval(k, T), T = f(1, 2, Z).").Single()["Z"].Is(new Integer(1));
        engine.Solve("nb_getval(k, T).").Single().ToString().Is("T = f(_G1,_G2,_G1)");
    }

    [Test]
    public void AnUncaughtError_KeepsTheValuesItHad()
    {
        var engine = new PrologEngine();
        var error = Assert.Catch<PrologException>(() => engine.Solve("X = 1, Y = [X, Z], catch(atom_length(f(Y), _), nothing, true).").Any())!;
        engine.FormatTerm(error.ErrorTerm).Is("error(type_error(atomic,f([1,_G1])),context(atom_length/2,_G2))");
    }

    [Test]
    public void Retract_TakesAHeadThatIsGivenByAVariable()
        => Log("assertz((foo(1) :- true)), H = foo(X), retract((H :- true)), \\+ foo(_)").Is("<H = foo(1), X = 1>");
}
