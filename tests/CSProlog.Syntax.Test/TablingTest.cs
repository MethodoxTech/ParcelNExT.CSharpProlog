namespace CSProlog.Test;

// Tabled predicates: :- table and what goes with it. The names and what they mean are those of SWI-Prolog's manual, section "Tabled execution (SLG resolution)".
public class TablingTest
{
    private const string Loop = "edge(a, b). edge(b, c). edge(c, a). edge(c, d).\n";

    private static PrologEngine Engine(string program)
    {
        var engine = new PrologEngine();
        engine.SetOutput(TextWriter.Null);
        engine.Consult(program);
        return engine;
    }

    // The answers as text, each with what it still depends on. A variable without a value is left out.
    private static string Answers(PrologEngine engine, string query)
        => string.Join(" ; ", engine.Solve(query, new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token).Select(solution =>
            string.Join(", ", [.. solution.VariableNames.Where(name => solution[name] is not Var).Select(name => name + "=" + engine.FormatTerm(solution[name])), .. solution.Residue])));

    private static string Answers(string program, string query) => Answers(Engine(program), query);

    private static string ErrorOf(PrologEngine engine, string query)
    {
        var exception = Assert.Catch<PrologException>(() => engine.Solve(query, new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token).ToList())!;
        return engine.FormatTerm(exception.ErrorTerm);
    }

    [TestCase("path(X, Y) :- path(X, Z), edge(Z, Y). path(X, Y) :- edge(X, Y).")]
    [TestCase("path(X, Y) :- edge(X, Y). path(X, Y) :- path(X, Z), edge(Z, Y).")]
    [TestCase("path(X, Y) :- edge(X, Y). path(X, Y) :- edge(X, Z), path(Z, Y).")]
    [TestCase("path(X, Y) :- path(X, Z), path(Z, Y). path(X, Y) :- edge(X, Y).")]
    [TestCase("path(X, Y) :- edge(X, Y). path(X, Y) :- longer(X, Y). longer(X, Y) :- path(X, Z), edge(Z, Y).")]
    [TestCase("path(X, Y) :- edge(X, Y). path(X, Y) :- longer(X, Y). :- table longer/2. longer(X, Y) :- path(X, Z), edge(Z, Y).")]
    public void Is_Path_FoundInALoop(string rules)
    {
        var engine = Engine(":- table path/2.\n" + Loop + rules);
        Answers(engine, "setof(Y, path(a, Y), L)").Is("L=[a,b,c,d]");
        Answers(engine, "setof(X, path(X, d), L)").Is("L=[a,b,c]");
        Answers(engine, "aggregate_all(count, path(_, _), N)").Is("N=12");
        Answers(engine, "path(a, d)").Is("");
        engine.Solve("path(a, d)").Count().Is(1);
        engine.Solve("path(d, _)").Any().Is(false);
        engine.Solve("path(X, X)").Count().Is(3);
    }

    [Test]
    public void Is_EachCall_WorkedOutOnce()
    {
        const string Program = """
            :- table fib/2.
            fib(0, 0).
            fib(1, 1).
            fib(N, F) :- N > 1, A is N - 1, B is N - 2, fib(A, X), fib(B, Y), F is X + Y.
            """;
        Answers(Program, "fib(300, F)").Is("F=222232244629420445529739893461909967206666939096499764990979600");
        Answers(Program, "fib(5000, F), D is F mod 1000000").EndsWith("D=" + Fibonacci(5000) % 1000000).Is(true);

        static System.Numerics.BigInteger Fibonacci(int n)
        {
            var (a, b) = (System.Numerics.BigInteger.Zero, System.Numerics.BigInteger.One);
            for (var i = 0; i < n; i++)
            {
                (a, b) = (b, a + b);
            }
            return a;
        }
    }

    // A nested call takes no stack, and a long line of calls that wait for each other is no problem.
    [TestCase(":- table deep/1. deep(0). deep(N) :- N > 0, M is N - 1, deep(M).", "deep(50000)")]
    [TestCase(":- table up/1. up(0). up(N) :- up(M), M < 5000, N is M + 1.", "up(5000)")]
    [TestCase(":- table far/2. next(X, Y) :- X < 299, Y is X + 1. next(299, 0). far(X, Y) :- next(X, Y). far(X, Y) :- next(X, Z), far(Z, Y).", "aggregate_all(count, far(0, _), 300)")]
    public void Large(string program, string query) => Engine(program).Solve(query, new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token).Count().Is(1);

    [Test]
    public void Is_LeftRecursiveGrammar_Parsed()
    {
        const string Program = """
            :- table expression//1.
            expression(X) --> expression(Y), "+", digit(Z), { X is Y + Z }.
            expression(X) --> expression(Y), "-", digit(Z), { X is Y - Z }.
            expression(X) --> digit(X).
            digit(X) --> [C], { code_type(C, digit(X)) }.
            """;
        Answers(Program, "phrase(expression(X), `9-3-2+1`)").Is("X=5");
    }

    private const string Roads = """
        road(a, b, 1). road(b, c, 1). road(a, c, 5). road(c, a, 1). road(c, d, 7).

        """;

    [Test]
    public void Is_BestAnswer_Kept()
    {
        Answers(Roads + ":- table cost(_, _, min). cost(X, Y, C) :- road(X, Y, C). cost(X, Y, C) :- cost(X, Z, A), road(Z, Y, B), C is A + B.", "cost(a, Y, C)")
            .Is("Y=b, C=1 ; Y=c, C=2 ; Y=a, C=3 ; Y=d, C=9");

        // The least term is the one with the least cost, and it brings its route along.
        Answers(Roads + ":- table route(_, _, min). route(X, Y, C-[X, Y]) :- road(X, Y, C). route(X, Y, C-[X|R]) :- road(X, Z, A), route(Z, Y, B-R), C is A + B.", "route(a, d, R)")
            .Is("R=9-[a,b,c,d]");
        Answers(Roads + ":- table seen(_, first, max). seen(Y, X, C) :- road(X, Y, C).", "seen(c, X, C)").Is("X=b, C=5");
        Answers(Roads + ":- table seen(_, -). seen(Y, X) :- road(X, Y, _).", "seen(c, X)").Is("X=b");
        Answers(Roads + ":- table far(_, po(better/2)). better(A, B) :- A < B. far(X, C) :- road(X, _, C).", "far(a, C)").Is("C=5");
        Answers(Roads + """
            :- table way(_, _, lattice(shorter/3)).
            shorter(P, Q, R) :- length(P, M), length(Q, N), ( M =< N -> R = P ; R = Q ).
            way(X, Y, [X, Y]) :- road(X, Y, _).
            way(X, Y, P) :- way(X, Z, Q), road(Z, Y, _), append(Q, [Y], P).
            """, "way(a, Y, P)").Is("Y=b, P=[a,b] ; Y=c, P=[a,c] ; Y=a, P=[a,c,a] ; Y=d, P=[a,c,d]");
    }

    // What is asked for is compared with the best answer. It does not make a worse one good enough.
    [Test]
    public void Is_BestAnswer_NotMadeByTheQuestion()
    {
        var engine = Engine(Roads + ":- table cost(_, _, min). cost(X, Y, C) :- road(X, Y, C). cost(X, Y, C) :- cost(X, Z, A), road(Z, Y, B), C is A + B.");
        Answers(engine, "cost(a, c, 5)").Is("");
        engine.Solve("cost(a, c, 5)").Any().Is(false);
        engine.Solve("cost(a, c, 2)").Any().Is(true);
        Answers(engine, "cost(c, C, C)").Is("");
    }

    [Test]
    public void Is_Undefined_WhatGoesRoundThroughANegation()
    {
        var engine = Engine("""
            :- table p/0, q/0, r/0, s/0, t/0.
            p :- tnot(q).
            q :- tnot(p).
            r :- tnot(s).
            s :- fail.
            t :- \+ t.
            u :- t ; r.
            """);
        engine.Solve("p").Single().Residue.Is("undefined");
        engine.Solve("t").Single().Residue.Is("undefined");
        engine.Solve("\\+ p").Single().Residue.Is("undefined");
        engine.Solve("r").Single().Residue.Count.Is(0);
        engine.Solve("s").Any().Is(false);
        engine.Solve("\\+ r").Any().Is(false);
        engine.Solve("u").Select(static solution => solution.Residue.Count).Is(1, 0);
        engine.Solve("undefined").Single().Residue.Is("undefined");
        Answers(engine, "call_delays(r, D)").Is("D=true");
        engine.Solve("call_delays(p, D), D \\== true").Count().Is(1);
        Answers(engine, "findall(x, p, L)").Is("L=[x], undefined");

        // What was tried before does not make the next answer uncertain.
        engine.Solve("( p, fail ; true )").Single().Residue.Count.Is(0);
    }

    // A position is won when some move leads to one that is lost. Those from which nobody can force anything are neither.
    [Test]
    public void Is_Game_Solved()
    {
        const string Program = ":- table win/1. win(X) :- move(X, Y), \\+ win(Y).\n";
        Answers(Program + "move(a, b). move(b, a). move(b, c). move(c, d).", "win(X)").Is("X=a, undefined ; X=b, undefined ; X=c");
        Answers(Program + "move(a, b). move(b, a). move(b, c).", "win(X)").Is("X=b");
        Answers(Program + "move(1, 2). move(2, 3). move(3, 4). move(1, 3).", "win(X)").Is("X=1 ; X=3");
    }

    // An answer that a condition, a findall/3 or a cut made from the lack of another one has to stand when all answers are known.
    [TestCase("c(X) :- ( c(1) -> X = 2 ; X = 1 ).", "c(_)")]
    [TestCase("c(X) :- c(Y), !, X is Y + 1. c(0).", "c(_)")]
    [TestCase("c(1) :- findall(Y, c(Y), []).", "c(_)")]
    [TestCase(":- table d/0. c(1) :- ( d -> fail ; true ). c(1) :- d. d :- c(1).", "c(_)")]
    public void Is_ContradictoryRule_AnError(string rules, string query)
    {
        var engine = Engine(":- table c/1.\n" + rules);
        ErrorOf(engine, query).Contains("'a rule asks for all answers of what depends on it").Is(true);

        // The next query finds nothing of it.
        engine.Solve("true").Any().Is(true);
        ErrorOf(engine, query).StartsWith("error(permission_error(complete,table,").Is(true);
    }

    [TestCase("ok(1). ok(X) :- all(L), length(L, X). all(L) :- findall(X, ok(X), L).", "ok(X)", "X=1")]
    [TestCase("ok(X) :- edge(a, X). ok(X) :- edge(Y, X), once(ok(Y)).", "ok(X)", "X=b ; X=c ; X=a ; X=d")]
    [TestCase("ok(X) :- edge(a, X). ok(X) :- edge(Y, X), ( ok(Y) -> true ; fail ).", "ok(X)", "X=b ; X=c ; X=a ; X=d")]
    [TestCase("ok(X) :- edge(a, X). ok(X) :- edge(Y, X), ( ok(Y) *-> true ; fail ).", "ok(X)", "X=b ; X=c ; X=a ; X=d")]
    public void Is_Decision_InARecursion_FineWhenItStands(string rules, string query, string expected)
        => Answers(":- table ok/1, all/1.\n" + Loop + rules, query).Split(" ; ").Order().Is(expected.Split(" ; ").Order());

    [Test]
    public void Is_WorseAnswer_ReadElsewhere_AnError()
        => ErrorOf(Engine(Roads.Replace("road(a, c, 5).", "road(a, c, 5). road(d, b, 1).") + """
            :- table cost(_, _, min), any/3.
            any(X, Y, C) :- road(X, Y, C).
            any(X, Y, C) :- cost(X, Z, A), road(Z, Y, B), C is A + B.
            cost(X, Y, C) :- any(X, Y, C).
            """), "cost(_, _, _)").Contains("this predicate has to keep only the best answer too").Is(true);

    [Test]
    public void Is_Answer_NewAfterAClauseChanged()
    {
        var engine = Engine("""
            :- dynamic edge/2, closed/1.
            :- table path/2.
            edge(a, b). edge(b, c).
            path(X, Y) :- edge(X, Y), \+ closed(Y).
            path(X, Y) :- path(X, Z), edge(Z, Y), \+ closed(Y).
            """);
        Answers(engine, "path(a, Y)").Is("Y=b ; Y=c");
        Answers(engine, "assertz(edge(c, d)), path(a, Y)").Is("Y=b ; Y=c ; Y=d");
        Answers(engine, "assertz(closed(c)), path(a, Y)").Is("Y=b");
        Answers(engine, "retract(closed(c)), path(a, Y)").Is("Y=b ; Y=c ; Y=d");
        Answers(engine, "retractall(edge(b, _)), path(a, Y)").Is("Y=b");
        engine.Consult("path(X, X) :- edge(X, _).");
        Answers(engine, "path(a, Y)").Is("Y=b ; Y=a");
        Answers(engine, "abolish_all_tables, path(a, Y)").Is("Y=b ; Y=a");

        engine.TabledAnswers.Is(2);
        engine.Solve("abolish_all_tables").Any().Is(true);
        engine.TabledAnswers.Is(0);

        // An answer that is being read is not changed by a clause that comes meanwhile.
        engine.Solve("path(a, Y), assertz(edge(a, x))").Count().Is(2);
        Answers(engine, "path(a, Y)").Contains("Y=x").Is(true);
    }

    [Test]
    public void Is_Answer_NewAfterClauseLooksAtAnother()
    {
        var engine = Engine(":- dynamic fact/1. :- table size/1. fact(1). size(N) :- findall(X, clause(fact(X), true), L), length(L, N).");
        Answers(engine, "size(N)").Is("N=1");
        Answers(engine, "assertz(fact(2)), size(N)").Is("N=2");
    }

    [Test]
    public void Is_LibraryPredicate_ReplacedLater()
    {
        var engine = Engine(":- table best/1. best(X) :- last([1, 2, 3], X).");
        Answers(engine, "best(X)").Is("X=3");
        engine.Consult("last([X|_], X).");
        Answers(engine, "best(X)").Is("X=1");
    }

    [Test]
    public void Is_Exception_LeavingNothingBehind()
    {
        var engine = Engine("""
            :- table up/1, down/1.
            up(X) :- down(Y), X is Y + 1, ( X > 3 -> throw(too_big(X)) ; true ).
            up(0).
            down(X) :- up(X).
            :- table safe/1.
            safe(X) :- catch(up(X), too_big(Y), X = big(Y)).
            """);
        ErrorOf(engine, "up(_)").Is("too_big(4)");
        Answers(engine, "catch(up(_), too_big(X), true)").Is("X=4");
        Answers(engine, "safe(X)").Is("X=big(4)");
        ErrorOf(engine, "down(_)").Is("too_big(4)");
    }

    [Test]
    public void Is_StoppedQuery_LeavingNothingBehind()
    {
        var engine = Engine(":- table n/1. n(0). n(X) :- n(Y), X is Y + 1. :- table m/1. m(X) :- member(X, [1, 2]).");
        using var stop = new CancellationTokenSource(200);
        Assert.Catch<OperationCanceledException>(() => engine.Solve("n(_)", stop.Token).Any());
        Answers(engine, "m(X)").Is("X=1 ; X=2");

        // A query that is left in the middle, and two that take turns.
        engine.Solve("m(X)").First()["X"].ToString().Is("1");
        using var one = engine.Solve("m(X)").GetEnumerator();
        using var other = engine.Solve("m(X)").GetEnumerator();
        (one.MoveNext() && other.MoveNext() && other.MoveNext() && one.MoveNext()).Is(true);
        one.Current["X"].ToString().Is("2");
        other.Current["X"].ToString().Is("2");
        (one.MoveNext() || other.MoveNext()).Is(false);
    }

    [TestCase("st(_)", 6)]
    [TestCase("st(f(_, _))", 2)]
    [TestCase("st(f(a, b))", 1)]
    [TestCase("st(f(a, _))", 2)]
    [TestCase("st(f(A, B)), A == B", 1)]
    [TestCase("st(X), number(X)", 2)]
    [TestCase("st([a, b]), st([a])", 1)]
    public void Is_Answer_WithVariables(string query, int answers)
    {
        var engine = Engine(":- table st/1. st(\"text\"). st(1.0). st(1). st(f(X, X)). st(f(_, _)). st(f(Y, Y)). st([a|_]). st(1).");
        engine.Solve(query).Count().Is(answers);
        engine.Solve(query).Count().Is(answers);
    }

    // What a variable still has to obey is a part of the answer.
    [Test]
    public void Is_Constraint_KeptWithTheAnswer()
    {
        var engine = Engine(":- table other/1. other(X) :- dif(X, a). other(b).");
        Answers(engine, "other(X)").Is("dif(X,a) ; X=b");
        engine.Solve("other(a)").Any().Is(false);
        engine.Solve("other(X), X = a").Any().Is(false);
        engine.Solve("other(X), X = c").Count().Is(1);
        var numbers = Engine(":- use_module(library(clpfd)). :- table s/2. s(X, Y) :- X in 1..5, Y #= X + 1. s(X, Y) :- X in 7..9, Y #> X, Y #< 12.");
        Answers(numbers, "s(3, Y)").Is("Y=4");
        Answers(numbers, "s(X, Y), Y #= 4").Is("X=3, Y=4");
        Answers(numbers, "s(X, Y), X #> 8, label([X, Y])").Is("X=9, Y=10 ; X=9, Y=11");
    }

    [Test]
    public void Declarations()
    {
        var engine = Engine("""
            :- use_module(library(tabling)).
            :- table a/1, b/1 as subsumptive.
            :- table([c/1, d/1]).
            :- table e(_, max),
               f(_, _, lattice(shorter/3)).
            table(oak). on(cup, table). plain(1). same :- table = table.
            a(1). b(1). c(1). d(1). e(x, 1). e(x, 3). e(x, 2).
            shorter(_, _, _).
            """);
        Answers(engine, "member(P, [a(_), b(_), c(_), d(_), e(_, _), f(_, _, _), plain(_)]), \\+ predicate_property(P, tabled)").Is("P=plain(_G1)");
        Answers(engine, "e(x, N)").Is("N=3");

        // "table" and "as" are words like others everywhere else.
        Answers(engine, "table(X)").Is("X=oak");
        Answers(engine, "on(cup, X)").Is("X=table");
        engine.Solve("same").Any().Is(true);
        Assert.Catch<PrologException>(() => engine.Consult(":- table spec as other as more."));
        Assert.Catch<PrologException>(() => engine.Consult("x(A) :- table A."));
    }

    [TestCase(":- table t(_, sum).", "error(domain_error(table_mode,sum)")]
    [TestCase(":- table t(_, lattice(join/2)).", "error(domain_error(table_mode,join/2)")]
    [TestCase(":- table t.", "error(type_error(predicate_indicator,t)")]
    [TestCase(":- table atom_length/2.", "error(permission_error(modify,static_procedure,atom_length/2),context(table/1")]
    [TestCase(":- table (is)/2.", "error(permission_error(modify,static_procedure,(is)/2)")]
    [TestCase(":- table T.", "error(instantiation_error")]
    public void Is_Declaration_Checked(string program, string expected)
    {
        var engine = new PrologEngine();
        var exception = Assert.Catch<PrologException>(() => engine.Consult(program))!;
        engine.FormatTerm(exception.ErrorTerm).StartsWith(expected).Is(true, engine.FormatTerm(exception.ErrorTerm));
    }

    [Test]
    public void Is_PredicateWithoutClauses_AnError()
    {
        ErrorOf(Engine(":- table nothing/1."), "nothing(_)").StartsWith("error(existence_error(procedure,nothing/1)").Is(true);
        Engine(":- dynamic nothing/1. :- table nothing/1.").Solve("nothing(_)").Any().Is(false);
    }

    [Test]
    public void Is_Declaration_Listed()
    {
        var engine = new PrologEngine();
        var output = new StringWriter { NewLine = "\n" };
        engine.SetOutput(output);
        engine.Consult(":- table a/1, b(_, min). a(1). b(x, 1).");
        engine.Solve("listing(a/1), listing(b/2)").Any().Is(true);
        output.ToString().Is(":- table a/1.\na(1).\n\n:- table b(_,min).\nb(x,1).\n\n");
    }

    // The first call and each answer are seen like those of any predicate. A call that is answered from the table shows no clauses.
    [Test]
    public void Is_Call_Traced()
    {
        var engine = Engine(":- table a/1. a(X) :- b(X). b(1). b(2).");
        var ports = new List<string>();
        engine.Tracer = step =>
        {
            ports.Add($"{step.Port} {step.Goal}");
            return ValueTask.FromResult(TraceAction.Continue);
        };
        engine.Solve("spy(a/1)").Any().Is(true);
        engine.Solve("a(X), X > 1").Count().Is(1);
        ports.RemoveAll(static port => port.Contains("spy"));
        ports.Select(static port => port.Split(' ')[0]).Is("Call", "Exit", "Redo", "Exit", "Fail");
        ports[1].Is("Exit a(1)");
        ports[3].Is("Exit a(2)");
    }
}
