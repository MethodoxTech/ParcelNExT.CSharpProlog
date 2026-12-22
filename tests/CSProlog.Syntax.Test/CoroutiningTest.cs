namespace CSProlog.Syntax.Test;

// Attributes of variables, and freeze/2, dif/2 and when/2, which stand on them. What they should do is taken from the manual of SWI-Prolog.
public class CoroutiningTest
{
    private static PrologEngine CreateEngine(string program = "")
    {
        var engine = new PrologEngine();
        engine.SetOutput(TextWriter.Null);
        engine.Consult(program);
        return engine;
    }

    private static string Answers(string goal, string program = "") => string.Join(" ; ", CreateEngine(program).Solve(goal).Take(20).Select(s => s.ToString()));

    [TestCase("freeze(X, atom(X)), X = a", "X = a")]
    [TestCase("freeze(X, atom(X)), X = 1", "")]
    [TestCase("X = a, freeze(X, Y = 1)", "X = a, Y = 1")]
    [TestCase("freeze(X, Y = 1), var(Y), X = a, Y == 1", "X = a, Y = 1")]
    [TestCase("freeze(X, (Y = 1 ; Y = 2)), X = a", "X = a, Y = 1 ; X = a, Y = 2")]
    [TestCase("freeze(X, L = [1|T]), freeze(X, T = [2]), X = go", "X = go, L = [1,2], T = [2]")]
    [TestCase("freeze(X, A = 1), freeze(Y, B = 2), X = Y, var(A), X = go", "X = go, A = 1, Y = go, B = 2")]
    [TestCase("freeze(X, fail), (X = 1 ; X = Y, Y = 2 ; true)", "freeze(X,fail)")]
    [TestCase("freeze(X, true), copy_term(X, Y, G), X = 1", "X = 1, G = [freeze(Y,true)]")]
    [TestCase("freeze(X, atom(X)), findall(X, member(X, [1, a, 2, b]), L)", "L = [a,b], freeze(X,atom(X))")]
    [TestCase("freeze(X, (write(x), throw(oops))), catch(X = 1, oops, true), var(X)", "freeze(X,(write(x),throw(oops)))")]
    public void Freeze(string goal, string expected) => Answers(goal).Is(expected);

    [TestCase("dif(X, Y), X = a, Y = b", "X = a, Y = b")]
    [TestCase("dif(X, Y), X = a, Y = a", "")]
    [TestCase("dif(X, a), X = a", "")]
    [TestCase("dif(X, a)", "dif(X,a)")]
    [TestCase("dif(a, b)", "true")]
    [TestCase("dif(a, a)", "")]
    [TestCase("dif(X, X)", "")]
    [TestCase("dif(X, Y), X = Y", "")]
    [TestCase("dif(f(X, Y), f(a, b)), X = a, Y = b", "")]
    [TestCase("dif(f(X, Y), f(a, b)), X = a, Y = c", "X = a, Y = c")]
    [TestCase("dif(f(X, Y), f(a, b)), X = a", "X = a, dif(f(a,Y),f(a,b))")]
    [TestCase("dif(f(X, Y), f(a, b)), X = c", "X = c")]
    [TestCase("dif(f(X, Y), f(Y, X)), X = 1, Y = 2", "X = 1, Y = 2")]
    [TestCase("dif(X, Y), Y = f(Z), X = f(W), Z = W", "")]
    [TestCase("dif(X, a), dif(X, b), member(X, [a, b, c, d])", "X = c ; X = d")]
    [TestCase("dif(X, a), memberchk(X, [a, b])", "X = b")]
    [TestCase("dif(X, a), X \\= a", "dif(X,a)")]
    [TestCase("dif(X, a), \\+ X = a, \\+ \\+ X = b", "dif(X,a)")]
    [TestCase("dif(A, B), dif(B, C), dif(A, C), member(A, [1, 2]), member(B, [1, 2]), member(C, [1, 2, 3])", "A = 1, B = 2, C = 3 ; A = 2, B = 1, C = 3")]
    [TestCase("dif(X, a), copy_term(X, Y), Y = a", "")]
    [TestCase("dif(X, a), copy_term_nat(X, Y), Y = a", "Y = a, dif(X,a)")]
    [TestCase("dif(X, a), frozen(X, G)", "G = dif(X,a), dif(X,a)")]
    [TestCase("dif(X, a), X = f(X)", "X = f(X)")]
    public void Dif(string goal, string expected) => Answers(goal).Is(expected);

    [TestCase("when(ground(X + Y), Z = ok), X = 1, var(Z), Y = 2", "X = 1, Y = 2, Z = ok")]
    [TestCase("when(nonvar(X), Y = 1), X = f(_)", "X = f(_G1), Y = 1")]
    [TestCase("when((nonvar(X), nonvar(Y)), Z = 1), Y = b, var(Z), X = a", "X = a, Y = b, Z = 1")]
    [TestCase("when((nonvar(X) ; nonvar(Y)), Z = 1), Y = b", "Y = b, Z = 1")]
    [TestCase("when(?=(X, Y), Z = known), X = 1, var(Z), Y = 2", "X = 1, Y = 2, Z = known")]
    [TestCase("when(?=(X, Y), Z = known), X = Y", "X = Y, Z = known")]
    [TestCase("when(ground(X), Y = 1)", "when(ground(X),Y=1)")]
    [TestCase("when(true_already, true)", "error(domain_error(when_condition,true_already),_G1)")]
    [TestCase("when(_, true)", "error(instantiation_error,_G1)")]
    [TestCase("when((nonvar(X) ; nonvar(Y)), (nb_getval(n, N), M is N + 1, nb_setval(n, M))), X = 1, Y = 1, nb_getval(n, T)", "X = 1, Y = 1, N = 0, M = 1, T = 1")]
    public void When(string goal, string expected)
    {
        var engine = CreateEngine(":- nb_setval(n, 0).");
        try
        {
            string.Join(" ; ", engine.Solve(goal).Select(s => s.ToString())).Is(expected);
        }
        catch (PrologException exception)
        {
            engine.FormatTerm(exception.ErrorTerm).Is(expected);
        }
    }

    // The example of the manual: a variable with a domain.
    private const string Domain = """
        :- module(domain, [domain/2]).
        domain(X, Dom) :- var(Dom), !, get_attr(X, domain, Dom).
        domain(X, List) :- list_to_ord_set(List, Domain), put_attr(Y, domain, Domain), X = Y.
        attr_unify_hook(Domain, Y) :-
            (   get_attr(Y, domain, Dom2)
            ->  ord_intersection(Domain, Dom2, NewDomain),
                (   NewDomain == [] -> fail
                ;   NewDomain = [Value] -> Y = Value
                ;   put_attr(Y, domain, NewDomain)
                )
            ;   var(Y) -> put_attr(Y, domain, Domain)
            ;   ord_memberchk(Y, Domain)
            ).
        """;

    [TestCase("domain(X, [a, b]), X = c", "")]
    [TestCase("domain(X, [a, b]), domain(X, [a, c])", "X = a")]
    [TestCase("domain(X, [a, b, c]), domain(X, [a, c])", "put_attr(X,domain,[a,c])")]
    [TestCase("domain(X, [a, b]), X = b", "X = b")]
    [TestCase("domain(X, [a, b]), domain(Y, [b, c]), X = Y", "X = b, Y = b")]
    public void Hooks_OfAModule(string goal, string expected) => Answers(goal, Domain).Is(expected);

    [Test]
    public void Hooks_OfSeveralModules()
    {
        const string Program = """
            first:attr_unify_hook(A, O) :- nb_getval(log, L), nb_setval(log, [first(A, O)|L]).
            second:attr_unify_hook(A, O) :- A \== O, nb_getval(log, L), nb_setval(log, [second(A, O)|L]).
            :- nb_setval(log, []).
            """;
        Answers("put_attr(X, first, 1), put_attr(X, second, 2), X = v, nb_getval(log, L)", Program).Is("X = v, L = [second(2,v),first(1,v)]");
        Answers("put_attr(X, second, 2), X = 2", Program).Is("");
        Answers("put_attr(X, second, 2), \\+ X = 2, X = 3", Program).Is("X = 3");
    }

    [TestCase("put_attr(X, m, v), get_attr(X, m, V)", "V = v, put_attr(X,m,v)")]
    [TestCase("put_attr(X, m, v), attvar(X), var(X), del_attr(X, m), \\+ attvar(X)", "true")]
    [TestCase("put_attr(X, m, 1), (put_attr(X, m, 2), fail ; get_attr(X, m, V))", "V = 1, put_attr(X,m,1)")]
    [TestCase("put_attr(X, m, 1), (del_attr(X, m), fail ; get_attr(X, m, V))", "V = 1, put_attr(X,m,1)")]
    [TestCase("\\+ get_attr(_, m, _), \\+ get_attr(a, m, _), del_attr(a, m)", "true")]
    [TestCase("put_attr(X, m, 1), Y = X, get_attr(Y, m, V), X == Y", "X = Y, V = 1, put_attr(Y,m,1)")]
    [TestCase("put_attr(X, m, Y), put_attr(Y, m, X), copy_term(X, Z), get_attr(Z, m, W), get_attr(W, m, Q), Q == Z, del_attr(X, m), del_attr(Y, m), del_attr(Z, m), del_attr(W, m)", "Z = Q")]
    [TestCase("term_attvars(f(X, Y), []), put_attr(Y, m, 1), term_attvars(f(X, Y), L), L == [Y], del_attr(Y, m)", "L = [Y]")]
    [TestCase("unifiable(f(X, Y), f(a, Z), U)", "U = [X=a,Z=Y]")]
    public void Attributes(string goal, string expected) => Answers(goal).Is(expected);

    [TestCase("put_attr(a, m, v)", "error(uninstantiation_error(a),context(put_attr/3,_G1))")]
    [TestCase("put_attr(_, 1, v)", "error(type_error(atom,1),context(put_attr/3,_G1))")]
    [TestCase("put_attr(X, nohook, v), X = 1", "error(existence_error(procedure,'nohook:attr_unify_hook'/2),'nohook:attr_unify_hook'/2)")]
    public void Errors(string goal, string expected)
    {
        var engine = CreateEngine();
        engine.FormatTerm(Assert.Catch<PrologException>(() => engine.Solve(goal).Any())!.ErrorTerm).Is(expected);
    }

    // What a solution depends on is there for a program to see too, not only in its text.
    [Test]
    public void ASolution_TellsWhatItDependsOn()
    {
        var solution = CreateEngine().Solve("dif(X, a), Y = f(X).").Single();
        solution.Solution.Residue.Single().ToString().Is("dif(X, a)");
        solution.Residue.Is("dif(X,a)");
        CreateEngine().Solve("X = 1.").Single().Solution.Residue.Count.Is(0);
    }

    // SEND + MORE = MONEY with dif/2 and freeze/2 alone: the digits differ, and each column is checked as soon as it is known.
    [Test]
    public void APuzzle_IsSolvedByWaitingGoals()
    {
        const string Program = """
            puzzle([S, E, N, D, M, O, R, Y]) :-
                Vars = [S, E, N, D, M, O, R, Y], all_different(Vars), dif(S, 0), dif(M, 0),
                column(D, E, 0, Y, C1), column(N, R, C1, E, C2), column(E, O, C2, N, C3), column(S, M, C3, O, C4), freeze(C4, C4 =:= M),
                digits([D, E, Y, N, R, O, S, M]).
            column(A, B, Carry, Digit, Out) :- when(ground([A, B, Carry]), (Sum is A + B + Carry, Digit is Sum mod 10, Out is Sum // 10)).
            all_different([]).
            all_different([X|Xs]) :- maplist(dif(X), Xs), all_different(Xs).
            digits([]).
            digits([X|Xs]) :- ( nonvar(X) -> true ; between(0, 9, X) ), digits(Xs).
            """;
        Answers("puzzle([S, E, N, D, M, O, R, Y])", Program).Is("S = 9, E = 5, N = 6, D = 7, M = 1, O = 0, R = 8, Y = 2");
    }
}
