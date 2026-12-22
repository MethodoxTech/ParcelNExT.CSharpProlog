namespace CSProlog.Syntax.Test;

// library(clpfd). The questions are those of its documentation at SWI-Prolog's, with the answers given there, and then what they leave out.
public class ClpfdTest
{
    private const string Program = """
        :- use_module(library(clpfd)).
        n_factorial(0, 1).
        n_factorial(N, F) :- N #> 0, N1 #= N - 1, F #= N * F1, n_factorial(N1, F1).
        nf(N, F) :- zcompare(C, N, 0), nf_(C, N, F).
        nf_(=, _, 1).
        nf_(>, N, F) :- F #= F0*N, N1 #= N - 1, nf(N1, F0).
        puzzle([S,E,N,D] + [M,O,R,E] = [M,O,N,E,Y]) :-
            Vars = [S,E,N,D,M,O,R,Y], Vars ins 0..9, all_different(Vars),
            S*1000 + E*100 + N*10 + D + M*1000 + O*100 + R*10 + E #= M*10000 + O*1000 + N*100 + E*10 + Y,
            M #\= 0, S #\= 0.
        sudoku(Rows) :-
            length(Rows, 9), maplist(same_length(Rows), Rows),
            append(Rows, Vs), Vs ins 1..9, maplist(all_distinct, Rows),
            transpose(Rows, Columns), maplist(all_distinct, Columns),
            Rows = [As,Bs,Cs,Ds,Es,Fs,Gs,Hs,Is], blocks(As, Bs, Cs), blocks(Ds, Es, Fs), blocks(Gs, Hs, Is).
        blocks([], [], []).
        blocks([N1,N2,N3|Ns1], [N4,N5,N6|Ns2], [N7,N8,N9|Ns3]) :- all_distinct([N1,N2,N3,N4,N5,N6,N7,N8,N9]), blocks(Ns1, Ns2, Ns3).
        problem(1, [[_,_,_,_,_,_,_,_,_],[_,_,_,_,_,3,_,8,5],[_,_,1,_,2,_,_,_,_],[_,_,_,5,_,7,_,_,_],[_,_,4,_,_,_,1,_,_],[_,9,_,_,_,_,_,_,_],[5,_,_,_,_,_,_,7,3],[_,_,2,_,1,_,_,_,_],[_,_,_,_,4,_,_,_,9]]).
        n_queens(N, Qs) :- length(Qs, N), Qs ins 1..N, safe_queens(Qs).
        safe_queens([]).
        safe_queens([Q|Qs]) :- safe_queens(Qs, Q, 1), safe_queens(Qs).
        safe_queens([], _, _).
        safe_queens([Q|Qs], Q0, D0) :- Q0 #\= Q, abs(Q0 - Q) #\= D0, D1 is D0 + 1, safe_queens(Qs, Q0, D1).
        trains([[1,2,0,1],[2,3,4,5],[2,3,0,1],[3,4,5,6],[3,4,2,3],[3,4,8,9]]).
        threepath(A, D, Ps) :-
            Ps = [[A,B,_T0,T1],[B,C,T2,T3],[C,D,T4,_T5]], T2 #> T1, T4 #> T3, trains(Ts), tuples_in(Ps, Ts).
        tasks_starts(Tasks, [S1,S2,S3]) :- Tasks = [task(S1,3,_,1,_), task(S2,2,_,1,_), task(S3,2,_,1,_)].
        two_consecutive_ones(Vs) :- automaton(Vs, [source(a),sink(c)], [arc(a,0,a),arc(a,1,b),arc(b,0,a),arc(b,1,c),arc(c,0,c),arc(c,1,c)]).
        sequence_inflexions(Vs, N) :-
            variables_signature(Vs, Sigs),
            automaton(Sigs, _, Sigs, [source(s),sink(i),sink(j),sink(s)],
                [arc(s,0,s), arc(s,1,j), arc(s,2,i), arc(i,0,i), arc(i,1,j,[C+1]), arc(i,2,i), arc(j,0,j), arc(j,1,j), arc(j,2,i,[C+1])], [C], [0], [N]).
        variables_signature([], []).
        variables_signature([V|Vs], Sigs) :- variables_signature_(Vs, V, Sigs).
        variables_signature_([], _, []).
        variables_signature_([V|Vs], Prev, [S|Sigs]) :- V #= Prev #<==> S #= 0, Prev #< V #<==> S #= 1, Prev #> V #<==> S #= 2, variables_signature_(Vs, V, Sigs).
        vs_n_num(Vs, N, Num) :- maplist(eq_b(N), Vs, Bs), sum(Bs, #=, Num).
        eq_b(X, Y, B) :- X #= Y #<==> B.
        """;

    private static PrologEngine CreateEngine(string program = Program)
    {
        var engine = new PrologEngine();
        engine.SetOutput(TextWriter.Null);
        engine.Consult(program);
        return engine;
    }

    private static string Answers(string goal, string program = Program) => string.Join(" ; ", CreateEngine(program).Solve(goal).Take(20).Select(static solution => solution.ToString()));

    // The names of variables that only the engine knows are its own business.
    [TestCase("X #= 1+2", "X = 3")]
    [TestCase("3 #= Y+2", "Y = 1")]
    [TestCase("X #> 3", "X in 4..sup")]
    [TestCase("X #\\= 20", "X in inf..19\\/21..sup")]
    [TestCase("2*X #= 10", "X = 5")]
    [TestCase("X*X #= 144", "X in -12\\/12")]
    [TestCase("4*X + 2*Y #= 24, X + Y #= 9, [X,Y] ins 0..sup", "X = 3, Y = 6")]
    [TestCase("X #= Y #<==> B, X in 0..3, Y in 4..5", "B = 0, X in 0..3, Y in 4..5")]
    [TestCase("X #= Y + Z, X in 0..5, copy_term([X,Y,Z], [X,Y,Z], Gs)", "Gs = [X in 0..5,Y+Z#=X], X in 0..5, Y+Z#=X")]
    [TestCase("X in 1..5, X #\\= 4, fd_dom(X, D)", "D = 1..3\\/5, X in 1..3\\/5")]
    [TestCase("n_factorial(47, F)", "F = 258623241511168180642964355153611979969197632389120000000000")]
    [TestCase("n_factorial(N, 1)", "N = 0 ; N = 1")]
    [TestCase("n_factorial(N, 3)", "")]
    [TestCase("nf(30, F)", "F = 265252859812191058636308480000000")]
    [TestCase("limit(3, nf(N, F))", "N = 0, F = 1 ; N = 1, F = 1 ; N = 2, F = 2")]
    [TestCase("puzzle(As+Bs=Cs), label(As)", "As = [9,5,6,7], Bs = [1,0,8,5], Cs = [1,0,6,5,2]")]
    [TestCase("n_queens(8, Qs), once(label(Qs))", "Qs = [1,5,8,6,3,7,2,4]")]
    [TestCase("X #= 4 #<==> B, X #\\= 4", "B = 0, X in inf..3\\/5..sup")]
    [TestCase("#\\ X in -3..0\\/10..80", "X in inf.. -4\\/1..9\\/81..sup")]
    [TestCase("X #= 2, X = 1+1", "")]
    [TestCase("X = 1+1, X #= 2, X = 1+1", "X = 1+1")]
    [TestCase("Vs = [A,B,C,D], Vs ins 1..4, all_different(Vs), A #< B, C #< D, A #< C, findall(pair(A,B)-pair(C,D), label(Vs), Ms), Ms = [M1,M2,M3], Vs = [1|_], B = 2, C = 3",
        "Vs = [1,2,3,4], A = 1, B = 2, C = 3, D = 4, Ms = [pair(1,2)-pair(3,4),pair(1,3)-pair(2,4),pair(1,4)-pair(2,3)], M1 = pair(1,2)-pair(3,4), M2 = pair(1,3)-pair(2,4), M3 = pair(1,4)-pair(2,3)")]
    [TestCase("maplist([X,D]>>(X in D), Vs, [1\\/3..4, 1..2\\/4, 1..2\\/4, 1..3, 1..3, 1..6]), all_distinct(Vs)", "")]
    [TestCase("[A,B,C] ins 0..sup, sum([A,B,C], #=, 100)", "A in 0..100, A+B+C#=100, B in 0..100, C in 0..100")]
    [TestCase("Vs = [X,Y,Z], Vs ins 0..1, vs_n_num(Vs, 4, Num)", "Vs = [X,Y,Z], Num = 0, X in 0..1, Y in 0..1, Z in 0..1")]
    [TestCase("vs_n_num([X,Y,Z], 2, 3)", "X = 2, Y = 2, Z = 2")]
    [TestCase("tuples_in([[X,Y]], [[1,2],[1,5],[4,0],[4,3]]), X = 4", "X = 4, Y in 0\\/3")]
    [TestCase("threepath(1, 4, Ps)", "Ps = [[1,2,0,1],[2,3,4,5],[3,4,8,9]]")]
    [TestCase("length(Vs, 3), Vs ins 0..3, serialized(Vs, [1,2,3]), label(Vs)", "Vs = [0,1,3] ; Vs = [2,0,3]")]
    [TestCase("Vs = [_,_,_], global_cardinality(Vs, [1-2,3-_]), label(Vs)", "Vs = [1,1,3] ; Vs = [1,3,1] ; Vs = [3,1,1]")]
    [TestCase("limit(6, (length(Vs, _), circuit(Vs), label(Vs)))", "Vs = [] ; Vs = [1] ; Vs = [2,1] ; Vs = [2,3,1] ; Vs = [3,1,2] ; Vs = [2,3,4,1]")]
    [TestCase("length(Vs, 3), two_consecutive_ones(Vs), label(Vs)", "Vs = [0,1,1] ; Vs = [1,1,0] ; Vs = [1,1,1]")]
    [TestCase("sequence_inflexions([1,2,3,3,2,1,3,0], N)", "N = 3")]
    [TestCase("length(Ls, 5), Ls ins 0..1, sequence_inflexions(Ls, 3), label(Ls)", "Ls = [0,1,0,1,0] ; Ls = [1,0,1,0,1]")]
    [TestCase("transpose([[1,2,3],[4,5,6],[7,8,9]], Ts)", "Ts = [[1,4,7],[2,5,8],[3,6,9]]")]
    [TestCase("chain([X,Y,Z], #>=)", "X#>=Y, Y#>=Z")]
    public void Documented(string goal, string expected) => Answers(goal).Is(expected);

    [Test]
    public void Documented_Money_Before_Any_Search()
        => Answers("puzzle([S,E,N,D]+[M,O,R,E]=[M,O,N,E,Y])").Is("S = 9, M = 1, O = 0, E in 4..7, all_different([9,E,N,D,1,0,R,Y]), 91*E+D+10*R#=90*N+Y, N in 5..8, D in 2..8, R in 2..8, Y in 2..8");

    [Test]
    public void Documented_Sudoku_Needs_No_Search()
        => Answers("problem(1, Rows), sudoku(Rows)").Is("Rows = [[9,8,7,6,5,4,3,2,1],[2,4,6,1,7,3,9,8,5],[3,5,1,9,2,8,7,4,6],[1,2,8,5,3,7,6,9,4],[6,3,4,8,9,2,1,5,7],[7,9,5,4,6,1,8,3,2],[5,1,9,2,8,6,4,7,3],[4,7,2,3,1,9,5,6,8],[8,6,3,7,4,5,2,1,9]]");

    // The first answer of ff depends on every value that every rule leaves out on the way, so these show that the search goes the way of SWI-Prolog's.
    [TestCase(80, "[1,3,5,44,42,4,50,7,68")]
    [TestCase(90, "[1,3,5,50,42,4,49,7,59")]
    public void Documented_Many_Queens(int count, string expected) => Answers($"n_queens({count}, Qs), once(labeling([ff], Qs))").StartsWith($"Qs = {expected},", StringComparison.Ordinal).IsTrue();

    [Test]
    public void Documented_Multiples() => Answers("findall(N, (N in 0..999, N mod 3 #= 0 #\\/ N mod 5 #= 0, indomain(N)), _Ns), sum(_Ns, #=, Sum)").Is("Sum = 233168");

    [Test]
    public void Documented_Schedule()
        => Answers("tasks_starts(_Tasks, Starts), Starts ins 0..10, cumulative(_Tasks, [limit(2)]), limit(2, label(Starts))").Is("Starts = [0,0,2] ; Starts = [0,0,3]");

    [TestCase("X #= Y", "X = Y, Y in inf..sup")]
    [TestCase("X #> Y, X #< Y", "X#>Y, X#<Y")]
    [TestCase("X #> Y, Y in 1..5, X in 0..4", "X in 2..4, X#>Y, Y in 1..3")]
    [TestCase("X #> Y, X = Y", "")]
    [TestCase("X in 1..5, Y in 4..9, X = Y", "X = Y, Y in 4..5")]
    [TestCase("X #\\= Y, X = Y", "")]
    [TestCase("X in 1..3, Y = f(X), X = 2", "X = 2, Y = f(2)")]
    [TestCase("X in 1..3, X = 4", "")]
    [TestCase("X in 1..3, findall(X, indomain(X), L)", "L = [1,2,3], X in 1..3")]
    [TestCase("X in 1..3, freeze(X, Y = got(X)), X #> 2", "X = 3, Y = got(3)")]
    [TestCase("X in 1..5, dif(X, 3), label([X]), X > 2", "X = 4 ; X = 5")]
    [TestCase("(X #> 3 ; X #< 0), X in -1..4", "X = 4 ; X = -1")]
    [TestCase("2*X #= 2*Y + 1", "")]
    [TestCase("2*X #\\= 2*Y + 1, 2*X #< 2*Y + 1", "X#=<Y")]
    [TestCase("2*X #= 2*Y + 1 #<==> B", "B = 0, X in inf..sup, Y in inf..sup")]
    [TestCase("X #= abs(Y), Y in -3..2", "X in 0..3, abs(Y)#=X, Y in -3..2")]
    [TestCase("X #= 7 // 2, Y #= -7 // 2, Z #= -7 div 2, V #= -7 mod 2, W #= -7 rem 2", "X = 3, Y = -3, Z = -4, V = 1, W = -1")]
    [TestCase("X #= 5 // Y, Y in 0..2", "X in 2\\/5, 5//Y#=X, Y in 1..2")]
    [TestCase("X #= 1 // 0", "")]
    [TestCase("X #= 1 // 0 #<==> B", "B = 0, X#=1#<==>_G1, _G1 in 0..1")]
    [TestCase("X #= 2^100", "X = 1267650600228229401496703205376")]
    [TestCase("2^X #= 1024", "X = 10")]
    [TestCase("X^3 #= -27", "X = -3")]
    [TestCase("X in 0..20, msb(X) #= 3", "X in 8..15")]
    [TestCase("X << 2 #= 12, Y >> 1 #= 3, Z /\\ 3 #= 2, Z in 0..9, V xor 5 #= 3, V in 0..15", "X = 3, V = 6, Y in 6..7, Z in 2\\/6")]
    [TestCase("max(X, 3) #= 5, min(Y, 3) #= 3", "X = 5, Y in 3..sup")]
    [TestCase("X in 0..3, B #<==> (X #> 1 #/\\ X #< 3), label([X])", "X = 0, B = 0 ; X = 1, B = 0 ; X = 2, B = 1 ; X = 3, B = 0")]
    [TestCase("X #> 3 #<== B, B = 1", "B = 1, X in 4..sup")]
    [TestCase("X #> 3 #==> Y #= 2, Y #> 2", "X in inf..3, Y in 3..sup")]
    [TestCase("X #> 3 #\\ X #> 5, X #> 4", "X = 5")]
    [TestCase("X #\\/ Y, X = 0", "X = 0, Y = 1")]
    [TestCase("X in 1..10, X mod 3 #= 0", "X in 3\\/6\\/9")]
    [TestCase("X in 1..3, Y in 1..3, all_distinct([X,Y,Z]), Z in 1..2, X in 1..2", "Y = 3, X in 1..2, all_distinct([X,3,Z]), Z in 1..2")]
    [TestCase("element(I, [10,20,30], V), V #> 15", "I in 2..3, element(I,[10,20,30],V), V in 20\\/30")]
    [TestCase("disjoint2([r(X,2,0,2), r(0,2,1,2)]), X in 0..3, label([X])", "X = 2 ; X = 3")]
    [TestCase("lex_chain([[X,Y],[1,0]]), X in 0..1, Y in 0..1, label([X,Y])", "X = 0, Y = 0 ; X = 0, Y = 1 ; X = 1, Y = 0")]
    [TestCase("Vs = [_,_], global_cardinality(Vs, [1-1,2-1], [cost(C, [[5,1],[2,7]])]), labeling([min(C)], Vs)", "Vs = [2,1], C = 3 ; Vs = [1,2], C = 12")]
    [TestCase("zcompare(O, 1, 2), zcompare(P, 2, 2), zcompare(Q, 3, 2)", "O = (<), P = (=), Q = (>)")]
    [TestCase("zcompare(O, X, 5), X in 1..9, O = (>)", "O = (>), X in 6..9")]
    [TestCase("zcompare(O, X, 5), X in 1..4", "O = (<), X in 1..4")]
    public void Beyond(string goal, string expected) => Answers(goal).Is(expected);

    [TestCase("X in 1..5, fd_inf(X, A), fd_sup(X, B), fd_size(X, C), fd_degree(X, D), fd_var(X)", "A = 1, B = 5, C = 5, D = 0, X in 1..5")]
    [TestCase("fd_dom(X, D), fd_size(X, S), \\+ fd_var(X)", "D = inf..sup, S = sup")]
    [TestCase("fd_dom(7, D), fd_size(7, S)", "D = 7..7, S = 1")]
    [TestCase("list_to_fdset([3,1,2,7], S), fdset_to_list(S, L), fdset_size(S, N), fdset_complement(S, C)", "S = 1..3\\/7, L = [1,2,3,7], N = 4, C = inf..0\\/4..6\\/8..sup")]
    [TestCase("X in 1..3 \\/ 7, fd_set(X, S), findall(Y, fdset_member(Y, S), L)", "S = 1..3\\/7, L = [1,2,3,7], X in 1..3\\/7")]
    [TestCase("range_to_fdset(1..5, S), fdset_del_element(S, 3, T), X in_set T, fdset_parts(T, A, B, R)", "S = 1..5, T = 1..2\\/4..5, A = 1, B = 2, R = 4..5, X in 1..2\\/4..5")]
    public void Asking_About_Domains(string goal, string expected) => Answers(goal).Is(expected);

    [TestCase("X in 1..3, Y in 1..2, labeling([down], [X,Y]), X + Y > 3", "X = 3, Y = 2 ; X = 3, Y = 1 ; X = 2, Y = 2")]
    [TestCase("X in 1..4, Y in 2..3, labeling([ff], [X,Y]), X =:= 4", "X = 4, Y = 2 ; X = 4, Y = 3")]
    [TestCase("X in 1..4, Y in 0..3, labeling([min], [X,Y]), X + Y =:= 1", "X = 1, Y = 0")]
    [TestCase("[X,Y] ins 1..3, X + Y #= 4, labeling([max(X)], [X,Y])", "X = 3, Y = 1 ; X = 2, Y = 2 ; X = 1, Y = 3")]
    [TestCase("[X,Y] ins 1..2, labeling([max(X), min(Y)], [X,Y])", "X = 2, Y = 1 ; X = 2, Y = 2 ; X = 1, Y = 1 ; X = 1, Y = 2")]
    [TestCase("[X,Y] ins 0..2, labeling([min(X*X - 2*X), max(Y), bisect], [X,Y])", "X = 1, Y = 2 ; X = 1, Y = 1 ; X = 1, Y = 0 ; X = 0, Y = 2 ; X = 2, Y = 2 ; X = 0, Y = 1 ; X = 2, Y = 1 ; X = 0, Y = 0 ; X = 2, Y = 0")]
    [TestCase("label([1,2])", "true")]
    [TestCase("label([])", "true")]
    public void Searching(string goal, string expected) => Answers(goal).Is(expected);

    [TestCase("X #= a", "domain_error(clpfd_expression,a)")]
    [TestCase("X #= 1.5", "domain_error(clpfd_expression,1.5)")]
    [TestCase("X in 1..a", "type_error(clpfd_domain,a)")]
    [TestCase("X in Y", "instantiation_error")]
    [TestCase("X #> 3, X = a", "type_error(integer,a)")]
    [TestCase("label([X])", "instantiation_error")]
    [TestCase("X #> 3, label([X])", "instantiation_error")]
    [TestCase("X in 1..3, labeling([fast], [X])", "domain_error(labeling_option,fast)")]
    [TestCase("X in 1..3, labeling([ff,min], [X])", "domain_error(labeling_option,min)")]
    [TestCase("X in 1..3, Y in 1..2, labeling([min(X+Y)], [X])", "instantiation_error")]
    [TestCase("sum([X], foo, 3)", "domain_error(scalar_product_relation,foo)")]
    [TestCase("5 #<==> X #> 3", "type_error(boolean,5)")]
    [TestCase("foo #\\/ X", "domain_error(clpfd_reifiable_expression,foo)")]
    public void Mistakes(string goal, string expected) => Answers($"catch(({goal}), error(Error, _), true), nonvar(Error), !", Program).Contains($"Error = {expected}", StringComparison.Ordinal).IsTrue();

    // Constraints that move one another's ends on and on come to rest, since a domain without an end does not have to be followed for ever.
    [Test]
    public void Endless_Domains_Come_To_Rest() => Answers("X #> Y, Y #> X, X #> 0, fd_sup(X, S)").StartsWith("S = sup, X in ", StringComparison.Ordinal).IsTrue();

    [Test]
    public void The_Operators_Come_With_The_Library()
    {
        Assert.Throws<PrologSyntaxException>(static () => Answers("X #= 1", ""));
        Answers("X = in, Y = [in, ins]", "").Is("X = in, Y = [in,ins]");
        Answers("X = (a in b), Y = (1..2)").Is("X = (a in b), Y = 1..2");
    }

    // A program that has a predicate by the name of one in the library keeps it, whether it comes before the library is asked for or after.
    [Test]
    public void A_Program_Keeps_Its_Own()
    {
        Answers("chain(a, X)", "chain(a, own). :- use_module(library(clpfd)).").Is("X = own");
        Answers("chain(a, X), Y #= 2", ":- use_module(library(clpfd)). chain(a, own).").Is("X = own, Y = 2");
    }

    [Test]
    public void Asking_For_The_Library_Twice_Does_No_Harm() => Answers("use_module(library(clpfd)), X #= 1 + 1", ":- use_module(library(clpfd)). :- use_module(library(clpfd)).").Is("X = 2");

    // What a query found is gone when it goes on, however the search went about it.
    [Test]
    public void Domains_Come_Back()
        => Answers("X in 1..3, Y in 1..3, X #< Y, ( label([X,Y]), fail ; true ), fd_dom(X, A), fd_dom(Y, B)").Is("A = 1..2, B = 2..3, X in 1..2, X#<Y, Y in 2..3");
}
