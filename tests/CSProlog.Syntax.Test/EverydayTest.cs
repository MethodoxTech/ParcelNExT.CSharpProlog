namespace CSProlog.Test;

// The predicates beyond ISO Prolog. What they should answer is taken from the manual of SWI-Prolog, whose examples are here as they are written there.
public class EverydayTest
{
    private static bool Holds(string goal, string program = "")
    {
        var engine = new PrologEngine();
        engine.SetOutput(TextWriter.Null);
        engine.Consult(program);
        return engine.Solve(goal).Any();
    }

    private static string ErrorOf(string goal, string program = "")
    {
        var engine = new PrologEngine();
        engine.SetOutput(TextWriter.Null);
        engine.Consult(program);
        var exception = Assert.Catch<PrologException>(() => engine.Solve(goal).Any())!;
        return engine.FormatTerm(exception.ErrorTerm);
    }

    private static string OutputOf(string goal)
    {
        var engine = new PrologEngine();
        var output = new StringWriter { NewLine = "\n" };
        engine.SetOutput(output);
        engine.Solve(goal).Any().Is(true);
        return output.ToString();
    }

    [TestCase("string(\"abc\"), atomic(\"abc\"), \\+ atom(\"abc\"), \\+ is_list(\"abc\"), \\+ compound(\"abc\")")]
    [TestCase("\"abc\" == \"abc\", \"abc\" \\== abc, \"abc\" \\= abc")]
    [TestCase("msort([f(x), \"s\", a, 1, 2.0, B], [V, 1, 2.0, a, \"s\", f(x)]), var(V), var(B)")]
    [TestCase("functor(\"abc\", N, A), N == \"abc\", A == 0, \"abc\" =.. L, L == [\"abc\"]")]
    [TestCase("copy_term(f(X, \"a\"), f(b, S)), S == \"a\", var(X)")]
    [TestCase("findall(X, member(X, [\"a\", \"b\"]), L), L == [\"a\", \"b\"]")]
    [TestCase("`ab` == [97, 98]")]
    [TestCase("X = \"a\\\"b\\n\", string_length(X, 4)")]
    [TestCase("X = '\\u00e9\\U0001F600\\s\\e', atom_length(X, 4)")]
    [TestCase("X is \"a\", X == 97")]
    public void Strings(string goal) => Holds(goal).Is(true);

    [TestCase("string_concat(\"ab\", cd, S), S == \"abcd\"")]
    [TestCase("string_concat(X, \"cd\", \"abcd\"), X == \"ab\"")]
    [TestCase("string_concat(\"ab\", X, \"abcd\"), X == \"cd\"")]
    [TestCase("\\+ string_concat(\"x\", _, \"abcd\")")]
    [TestCase("findall(X-Y, string_concat(X, Y, \"ab\"), L), L == [\"\"-\"ab\", \"a\"-\"b\", \"ab\"-\"\"]")]
    [TestCase("atom_concat(a, 1, X), X == a1, atom_concat(\"a\", b, Y), Y == ab, atom_concat(a, b, \"ab\")")]
    [TestCase("text_concat(a, \"b\", X), X == \"ab\", text_concat(a, b, Y), Y == ab")]
    [TestCase("atom_length(12345, 5), atom_length(\"abc\", 3), string_length(abc, 3), string_length([a, b], 2), string_length([], 0)")]
    [TestCase("atom_chars(123, L), L == ['1', '2', '3'], atom_codes(\"ab\", M), M == [97, 98]")]
    [TestCase("string_chars(S, [a, b]), S == \"ab\", string_chars(\"ab\", L), L == [a, b]")]
    [TestCase("string_codes(S, [97, 98]), S == \"ab\", string_codes(\"ab\", L), L == [97, 98]")]
    [TestCase("string_to_atom(\"ab\", A), A == ab, string_to_atom(S, ab), S == \"ab\"")]
    [TestCase("atom_string(A, \"ab\"), A == ab, atom_string(42, S), S == \"42\"")]
    [TestCase("atom_number('42', X), X == 42, atom_number('0x1A', Y), Y == 26, atom_number(A, 5), A == '5'")]
    [TestCase("\\+ atom_number(foo, _), \\+ atom_number('', _), \\+ atom_number('4 2', _)")]
    [TestCase("number_string(X, \" 42 \"), X == 42, number_string(4.5, S), S == \"4.5\", \\+ number_string(_, \"x\")")]
    [TestCase("string_code(1, \"abc\", X), X == 97, \\+ string_code(0, \"abc\", _), \\+ string_code(4, \"abc\", _)")]
    [TestCase("sub_string(\"hello world\", 6, 5, A, S), A == 0, S == \"world\"")]
    [TestCase("sub_string(\"hello\", B, _, 0, \"llo\"), B == 2, sub_atom(hello, 0, 2, _, X), X == he")]
    [TestCase("string_upper(\"abc\", U), U == \"ABC\", string_lower('ABC', L), L == \"abc\", upcase_atom(\"ab c\", A), A == 'AB C', downcase_atom('AB', B), B == ab")]
    [TestCase("text_to_string([a, b], S), S == \"ab\", text_to_string([], E), E == \"\", text_to_string(ab, T), T == \"ab\"")]
    [TestCase("term_to_atom(f(X, 'B', \"s\"), A), term_to_atom(T, A), T = f(Y, 'B', \"s\"), var(X), var(Y)")]
    [TestCase("term_to_atom(X, 'foo(A, B, A)'), X = foo(P, Q, R), P == R, P \\== Q")]
    [TestCase("term_string(T, \"foo(Bar, Baz)\"), T = foo(_, _), term_string(f('A'), S), S == \"f('A')\"")]
    [TestCase("atom_to_term('foo(X, Y, X)', T, B), B = ['X' = V, 'Y' = W], T == foo(V, W, V)")]
    public void Text(string goal) => Holds(goal).Is(true);

    // The examples of split_string/4, and its tests, in the manual.
    [TestCase("\"a.b.c.d\"", ".", "", "[\"a\",\"b\",\"c\",\"d\"]")]
    [TestCase("\"/home//jan///nice/path\"", "/", "", "[\"\",\"home\",\"\",\"jan\",\"\",\"\",\"nice\",\"path\"]")]
    [TestCase("\"/home//jan///nice/path\"", "/", "/", "[\"home\",\"jan\",\"nice\",\"path\"]")]
    [TestCase("\"SWI-Prolog, 7.0\"", ",", " ", "[\"SWI-Prolog\",\"7.0\"]")]
    [TestCase("\"  SWI-Prolog  \"", "", " ", "[\"SWI-Prolog\"]")]
    [TestCase("\" \"", "", " ", "[\"\"]")]
    [TestCase("\"\"", "", "", "[\"\"]")]
    [TestCase("\".a.b.c.d.\"", ".", "", "[\"\",\"a\",\"b\",\"c\",\"d\",\"\"]")]
    [TestCase("\".a.b.c.d.\"", ".", ".", "[\"a\",\"b\",\"c\",\"d\"]")]
    [TestCase("\"a.b...c.d\"", ".", "", "[\"a\",\"b\",\"\",\"\",\"c\",\"d\"]")]
    [TestCase("\"a.b...c.d\"", ".", ".", "[\"a\",\"b\",\"c\",\"d\"]")]
    [TestCase("'a, ,b'", ",", " ", "[\"a\",\"\",\"b\"]")]
    public void SplitString(string text, string separators, string padding, string expected)
        => Holds($"split_string({text}, \"{separators}\", \"{padding}\", L), L == {expected}").Is(true);

    [TestCase("atomic_list_concat([a, \"b\", 1, 2.5], A), A == 'ab12.5'")]
    [TestCase("atomic_list_concat([gnu, gnat], -, A), A == 'gnu-gnat'")]
    [TestCase("atomic_list_concat(L, -, 'gnu-gnat'), L == [gnu, gnat]")]
    [TestCase("atomic_list_concat([gnu, X], -, 'gnu-gnat'), X == gnat")]
    [TestCase("\\+ atomic_list_concat([a, _], -, 'gnu-gnat')")]
    [TestCase("atomic_list_concat([a, b], -, 'a-b'), \\+ atomic_list_concat([a, b], -, 'a-c')")]
    [TestCase("atomic_list_concat(L, ',', ''), L == ['']")]
    public void AtomicListConcat(string goal) => Holds(goal).Is(true);

    [TestCase("char_type(a, alpha), char_type('1', digit), \\+ char_type(a, digit), char_type('_', csym), char_type(' ', space), char_type(x, xdigit(_)) -> fail ; true")]
    [TestCase("char_type('7', digit(W)), W == 7, char_type(f, xdigit(X)), X == 15")]
    [TestCase("char_type('A', upper(L)), L == a, char_type(a, lower(U)), U == 'A', \\+ char_type(a, upper(_))")]
    [TestCase("char_type(a, to_upper(U)), U == 'A', code_type(0'a, to_upper(C)), C == 0'A")]
    [TestCase("findall(C, char_type(C, digit(_)), L), atomic_list_concat(L, '0123456789')")]
    [TestCase("char_type('(', paren(C)), C == ')', char_type('.', period), char_type('\"', quote), char_type(',', punct)")]
    [TestCase("findall(T, (char_type(a, T), atom(T)), L), memberchk(alpha, L), memberchk(lower, L), \\+ memberchk(upper, L)")]
    [TestCase("code_type(0'5, digit), code_type('5', digit)")]
    public void CharacterTypes(string goal) => Holds(goal).Is(true);

    // The examples of format/2 in the manual, and what C prints for the same numbers.
    [TestCase("format(\"~w and ~a~n\", [f(x), b])", "f(x) and b\n")]
    [TestCase("format('Hello')", "Hello")]
    [TestCase("format(\"~w\", hello)", "hello")]
    [TestCase("format(\"~w ~q ~a\", ['A b', 'A b', 'A b'])", "A b 'A b' A b")]
    [TestCase("format(\"~q\", [\"s\"]), format(\"~w\", [\"s\"])", "\"s\"s")]
    [TestCase("format(\"~k\", [1+2])", "+(1,2)")]
    [TestCase("format(\"~d ~D ~2d ~2D\", [1234567, 1234567, 1234567, 1234567])", "1234567 1,234,567 12345.67 12,345.67")]
    [TestCase("format(\"~1d ~2d ~2d ~D\", [29, 5, -5, -1234])", "2.9 0.05 -0.05 -1,234")]
    [TestCase("format(\"~D ~1D\", [29876, 29876])", "29,876 2,987.6")]
    [TestCase("format(\"~d\", [3 + 4])", "7")]
    [TestCase("format(\"~3e ~0f ~2f\", [16.66666, 16.66666, 16.66666])", "1.667e+01 17 16.67")]
    [TestCase("format(\"~g ~g ~g ~g\", [1000000000.0, 0.1, 100000.0, 0.00001])", "1e+09 0.1 100000 1e-05")]
    [TestCase("format(\"~4f ~f ~2f\", [2, 0.5, -0.001])", "2.0000 0.500000 -0.00")]
    [TestCase("format(\"~2f ~2f ~0f ~0f\", [0.125, 0.375, 2.5, 3.5])", "0.12 0.38 2 4")]
    [TestCase("format(\"~2f\", [2**100])", "1267650600228229401496703205376.00")]
    [TestCase("format(\"~20f\", [0.1])", "0.10000000000000000555")]
    [TestCase("format(\"~8r ~r ~16r ~16R ~2r\", [64, 13, 255, 255, -5])", "100 15 ff FF -101")]
    [TestCase("format(\"~s ~s ~s\", [\"abc\", [100, 101], [f, g]])", "abc de fg")]
    [TestCase("format(\"~c~3c\", [97, 98])", "abbb")]
    [TestCase("format(\"~*c~w\", [3, 0'x, end])", "xxxend")]
    [TestCase("format(\"~i~w~~\", [skipped, shown])", "shown~")]
    [TestCase("format(\"~2n\")", "\n\n")]
    [TestCase("format(\"~Na~N~Nb\")", "a\nb")]
    [TestCase("format(\"~@\", [(write(a), write(b))])", "ab")]
    [TestCase("format(\"~p\", ['A'])", "'A'")]
    [TestCase("format(\"[~w~t~10|]\", [abc])", "[abc      ]")]
    [TestCase("format(\"[~t~w~10|]\", [abc])", "[      abc]")]
    [TestCase("format(\"[~t~w~t~11|]\", [abc])", "[   abc    ]")]
    [TestCase("format(\"~`-t~30|~n\")", "------------------------------\n")]
    [TestCase("format(\"~w~t~8|~w~t~8+~w\", [a, b, c])", "a       b       c")]
    [TestCase("format(\"~w~30|~w\", [a, b])", "a                             b")]
    [TestCase("format(\"~t~d~6|~t~d~12|~n\", [123, 45])", "   123    45\n")]
    [TestCase("format(\"~w~3|~w\", [abcdef, g])", "abcdefg")]
    [TestCase("write(abc), format(\"~t~w~10|~w\", [x, y])", "abc      xy")]
    [TestCase("format(\"one~ntwo~t~5||~n\")", "one\ntwo  |\n")]
    [TestCase("format(user_error, \"~w\", [x]), writeln(user_output, y), nl(user_error)", "xy\n\n")]
    public void Format(string goal, string expected) => OutputOf(goal).Is(expected);

    [TestCase("format(atom(A), \"~d-~2f\", [3, 1.5]), A == '3-1.50'")]
    [TestCase("format(string(S), \"~a\", [b]), S == \"b\", format(codes(C), \"b\", []), C == [98], format(chars(D), \"b\", []), D == [b], format(codes(E, T), \"b\", []), E == [98|T]")]
    [TestCase("with_output_to(atom(A), (write(a), write(b))), A == ab")]
    [TestCase("with_output_to(string(S), (member(X, [1, 2]), write(X))), S == \"1\", X == 1")]
    [TestCase("with_output_to(atom(A), (write(x), with_output_to(atom(B), write(y)), write(z))), A == xz, B == y")]
    [TestCase("\\+ with_output_to(atom(_), (write(a), fail)), with_output_to(atom(B), write(b)), B == b")]
    [TestCase("catch(with_output_to(atom(_), (write(a), throw(oops))), oops, true), with_output_to(atom(B), write(b)), B == b")]
    [TestCase("with_output_to(atom(A), format(\"~t~w~5|\", [x])), A == '    x'")]
    [TestCase("with_output_to(atom(A), forall(member(X, [1, 2, 3]), write(X))), A == '123'")]
    public void OutputAsText(string goal) => Holds(goal).Is(true);

    [TestCase("format(\"~a\", [])", "error(format(\"not enough arguments\"),context(format/2,_G1))")]
    [TestCase("format(\"~a\", [a, b])", "error(format(\"too many arguments\"),context(format/2,_G1))")]
    [TestCase("format(\"~y\", [a])", "error(format(\"unknown directive ~y\"),context(format/2,_G1))")]
    [TestCase("format(\"~d\", [1.5])", "error(type_error(integer,1.5),context(format/2,_G1))")]
    [TestCase("format(nowhere, \"a\", [])", "error(existence_error(stream,nowhere),context(format/3,_G1))")]
    public void FormatErrors(string goal, string expected) => ErrorOf(goal).Is(expected);

    [Test]
    public void AFailedFormat_WritesNothing()
    {
        var engine = new PrologEngine();
        var output = new StringWriter();
        engine.SetOutput(output);
        engine.Solve("catch(format(\"abc ~a\", []), _, true).").Any().Is(true);
        output.ToString().Is("");
    }

    // A query that is given up inside with_output_to/2 leaves the output of the engine as it was.
    [Test]
    public void AQueryGivenUp_StopsCollectingOutput()
    {
        var engine = new PrologEngine();
        var output = new StringWriter();
        engine.SetOutput(output);
        using (var stop = new CancellationTokenSource(50))
        {
            Assert.Catch<OperationCanceledException>(() => engine.Solve("with_output_to(atom(_), (write(lost), repeat, fail)).", stop.Token).Any());
        }
        engine.Solve("write(kept).").Any().Is(true);
        output.ToString().Is("kept");
    }

    private const string Helpers = "double(X, Y) :- Y is X * 2.  add(X, A, B) :- B is A + X.  positive(X) :- X > 0.  sum3(X, Y, Z) :- Z is X + Y.  cmp(X, O) :- compare(O, X, 5).  by_length(O, A, B) :- length(A, M), length(B, N), compare(O, M, N).  number_of(o-X, X).";

    [TestCase("maplist(double, [1, 2, 3], L), L == [2, 4, 6]")]
    [TestCase("maplist(positive, [1, 2]), \\+ maplist(positive, [1, -2]), maplist(positive, [])")]
    [TestCase("maplist(sum3, [1, 2], [10, 20], L), L == [11, 22]")]
    [TestCase("maplist(number_of, L, [a, b]), L == [o-a, o-b]")]
    [TestCase("length(L, 2), maplist(=(x), L), L == [x, x]")]
    [TestCase("\\+ maplist(sum3, [1, 2], [10], _)")]
    [TestCase("foldl(add, [1, 2, 3], 0, S), S == 6, foldl([X, Y, A, B]>>(B is A + X * Y), [1, 2], [3, 4], 0, P), P == 11")]
    [TestCase("include(positive, [1, -2, 3], L), L == [1, 3], exclude(positive, [1, -2, 3], M), M == [-2]")]
    [TestCase("partition(positive, [1, -2, 3], I, O), I == [1, 3], O == [-2]")]
    [TestCase("partition(cmp, [3, 5, 7, 4], L, E, G), L == [3, 4], E == [5], G == [7]")]
    [TestCase("convlist([X, Y]>>(X > 0, Y is X * X), [1, -2, 3], L), L == [1, 9]")]
    [TestCase("predsort(by_length, [[a, b], [c], [d, e, f], [g]], L), L == [[c], [a, b], [d, e, f]]")]
    [TestCase("predsort([O, A, B]>>compare(O, B, A), [1, 3, 2, 3], L), L == [3, 2, 1]")]
    [TestCase("aggregate_all(count, member(_, [a, b]), N), N == 2, aggregate_all(count, fail, Z), Z == 0")]
    [TestCase("aggregate_all(sum(X), member(X, [1, 2.5]), S), S =:= 3.5, aggregate_all(sum(X * 2), member(X, [1, 2]), T), T == 6, aggregate_all(sum(X), member(X, []), Z), Z == 0")]
    [TestCase("aggregate_all(max(X), member(X, [1, 3, 2]), M), M == 3, aggregate_all(min(X), member(X, [2, 1]), N), N == 1, \\+ aggregate_all(max(X), member(X, []), _)")]
    [TestCase("aggregate_all(max(N, W), member(W-N, [a-1, b-3, c-3]), M), M == max(3, b), aggregate_all(min(N, W), member(W-N, [a-1, b-3]), K), K == min(1, a)")]
    [TestCase("aggregate_all(max(X), member(X, [apple, pear, fig]), M), M == pear")]
    [TestCase("aggregate_all(bag(X), member(X, [c, a, c]), B), B == [c, a, c], aggregate_all(set(X), member(X, [c, a, c]), S), S == [a, c]")]
    [TestCase("aggregate_all(r(count, max(X), min(X), sum(X)), member(X, [4, 2, 6]), R), R == r(3, 6, 2, 12)")]
    [TestCase("aggregate_all(count, X, member(X-_, [a-1, a-2, b-1]), N), N == 2")]
    [TestCase("findall(K-N, aggregate(count, V^member(K-V, [b-1, a-2, b-3]), N), L), L == [a-1, b-2]")]
    [TestCase("\\+ aggregate(sum(X), member(X, []), _)")]
    [TestCase("findall(X, member(X, [a, b]), L, [c]), L == [a, b, c]")]
    public void AppliedToLists(string goal) => Holds(goal, Helpers).Is(true);

    [TestCase("N = 5, maplist({N}/[X, Y]>>(Y is X + N), [1, 2], L), L == [6, 7]")]
    [TestCase("maplist([X, Y]>>(Z is X * 2, Y = Z), [1, 2, 3], L), L == [2, 4, 6]")]
    [TestCase("maplist([X]>>(Y = X), [1, 2]), var(Y)")]
    [TestCase("maplist({Y}/[X]>>(Y = X), [1, 1]), Y == 1, \\+ maplist({Z}/[X]>>(Z = X), [1, 2])")]
    [TestCase("maplist([X, Y]>>atom_length(X, Y), [a, bcd], L), L == [1, 3]")]
    [TestCase("maplist([X]>>atom_length(X), [a, bcd], L), L == [1, 3]")]
    [TestCase("maplist([X-Y, Y-X]>>true, [a-1, b-2], L), L == [1-a, 2-b]")]
    [TestCase("call([X]>>(X = a), Y), Y == a")]
    [TestCase("F = [X, Y]>>(Y is X + 1), call(F, 1, A), call(F, 2, B), A == 2, B == 3")]
    public void Lambdas(string goal) => Holds(goal).Is(true);

    [TestCase("append([[a], [b, c], []], L), L == [a, b, c], findall(X-Y, append([X, Y], [a]), P), P == [[]-[a], [a]-[]]")]
    [TestCase("delete([a, b, a, c], a, L), L == [b, c], subtract([1, 2, 3], [2], M), M == [1, 3]")]
    [TestCase("union([1, 2], [2, 3], U), U == [1, 2, 3], intersection([1, 2, 3], [3, 1], I), I == [1, 3], subset([1], [2, 1])")]
    [TestCase("flatten([1, [2, [3, []]], X], L), L == [1, 2, 3, X], flatten(a, M), M == [a]")]
    [TestCase("findall(P, permutation([1, 2, 3], P), L), length(L, 6), sort(L, S), length(S, 6), permutation([1, 2], [2, 1]), permutation(Q, [1]), Q == [1]")]
    [TestCase("list_to_set([a, b, a, 1, 1.0, X, Y, X], L), L == [a, b, 1, 1.0, X, Y]")]
    [TestCase("sum_list([1, 2, 3], S), S == 6, sum_list([], Z), Z == 0, max_list([1, 3, 2], M), M == 3, min_list([2, 1.5], N), N == 1.5, \\+ max_list([], _)")]
    [TestCase("numlist(1, 5, L), L == [1, 2, 3, 4, 5], \\+ numlist(5, 1, _)")]
    [TestCase("max_member(M, [a, f(x), 3]), M == f(x), min_member(N, [a, f(x), 3]), N == 3")]
    [TestCase("nth0(1, [a, b, c], X, R), X == b, R == [a, c], nth1(2, L, x, [a, b]), L == [a, x, b]")]
    [TestCase("select(b, [a, b, c], x, L), L == [a, x, c], selectchk(a, [a, b, a], R), R == [b, a]")]
    [TestCase("findall(X-Y, nextto(X, Y, [a, b, c]), L), L == [a-b, b-c], last([1, 2], Z), Z == 2")]
    [TestCase("same_length([a, b], L), length(L, 2), prefix([a], [a, b]), is_set([a, b]), \\+ is_set([a, a])")]
    [TestCase("clumped([a, a, b, a], L), L == [a-2, b-1, a-1]")]
    [TestCase("pairs_keys_values(P, [a, b], [1, 2]), P == [a-1, b-2], pairs_keys(P, K), K == [a, b], pairs_values(P, V), V == [1, 2], transpose_pairs(P, T), T == [1-a, 2-b]")]
    [TestCase("group_pairs_by_key([a-1, a-2, b-3], G), G == [a-[1, 2], b-[3]], map_list_to_pairs(atom_length, [ab, c], P), P == [2-ab, 1-c]")]
    [TestCase("sort(0, @>=, [1, 3, 2, 3], L), L == [3, 3, 2, 1], sort(0, @>, [1, 3, 2, 3], M), M == [3, 2, 1]")]
    [TestCase("sort(1, @=<, [f(2, a), f(1, b), f(2, c)], L), L == [f(1, b), f(2, a), f(2, c)], sort(1, @<, [f(2, a), f(1, b), f(2, c)], M), M == [f(1, b), f(2, a)]")]
    [TestCase("ord_union([a, c], [b, c], U), U == [a, b, c], ord_subtract([a, b, c], [b], S), S == [a, c], ord_intersection([a, b, c], [b, d], I), I == [b], ord_memberchk(b, [a, b]), \\+ ord_memberchk(z, [a, b]), ord_symdiff([a, b], [b, c], D), D == [a, c]")]
    [TestCase("list_to_ord_set([b, a, b], S), S == [a, b], ord_add_element(S, c, T), T == [a, b, c], ord_del_element(T, a, R), R == [b, c], ord_subset([a], S)")]
    [TestCase("findall(S-R, subseq([a, b], S, R), L), length(L, 4), memberchk([a]-[b], L)")]
    public void Lists(string goal) => Holds(goal).Is(true);

    // Words that are operators in SWI-Prolog for what this engine has no use for stay ordinary words.
    [TestCase("writeq(a-table)", "a-table")]
    [TestCase("writeq([public, table, as])", "[public,table,as]")]
    public void OrdinaryWords(string goal, string expected) => OutputOf(goal).Is(expected);

    [Test]
    public void AssociationLists()
    {
        Holds("list_to_assoc([b-2, a-1], A), get_assoc(a, A, X), X == 1, \\+ get_assoc(z, A, _), put_assoc(c, A, 3, B), put_assoc(a, B, 9, C), assoc_to_list(C, L), L == [a-9, b-2, c-3]").Is(true);
        Holds("list_to_assoc([a-1, b-2, c-3], A), del_assoc(b, A, V, B), V == 2, assoc_to_keys(B, K), K == [a, c], assoc_to_values(B, W), W == [1, 3]").Is(true);
        Holds("list_to_assoc([a-1, b-2], A), findall(K-V, gen_assoc(K, A, V), L), L == [a-1, b-2], max_assoc(A, X, _), X == b, min_assoc(A, Y, _), Y == a").Is(true);
        Holds("list_to_assoc([a-1, b-2], A), map_assoc([X, Y]>>(Y is X * 10), A, B), assoc_to_values(B, L), L == [10, 20]").Is(true);
        ErrorOf("list_to_assoc([a-1, a-2], _)").Is("error(domain_error(unique_key_pairs,[a-1,a-2]),_G1)");
    }

    // Puts and deletes in a scattered order, and checks against a sorted list that the tree holds the same and stays balanced.
    [Test]
    public void AssociationLists_StayBalanced()
    {
        const string Program = """
            fill(N, N, A, A) :- !.
            fill(I, N, A0, A) :- K is (I * 7919) mod 10007, put_assoc(K, A0, I, A1), J is I + 1, fill(J, N, A1, A).
            empty(N, N, A, A) :- !.
            empty(I, N, A0, A) :- K is (I * 7919) mod 10007, del_assoc(K, A0, I, A1), J is I + 1, empty(J, N, A1, A).
            balanced(t, 0).
            balanced(t(_, _, H, L, R), H) :- balanced(L, HL), balanced(R, HR), abs(HL - HR) =< 1, H =:= max(HL, HR) + 1.
            """;
        Holds("empty_assoc(E), fill(0, 2000, E, A), balanced(A, H), H =< 15, assoc_to_keys(A, K), length(K, 2000), sort(K, K), empty(0, 1500, A, B), balanced(B, _), assoc_to_keys(B, M), length(M, 500), sort(M, M)", Program).Is(true);
    }

    [TestCase("findall(X, limit(2, member(X, [a, b, c])), L), L == [a, b], findall(X, limit(5, member(X, [a])), M), M == [a], \\+ limit(0, true), limit(infinite, true)")]
    [TestCase("findall(X, offset(1, member(X, [a, b, c])), L), L == [b, c]")]
    [TestCase("findall(X, limit(1, offset(1, member(X, [a, b, c]))), L), L == [b]")]
    [TestCase("call_nth(member(X, [a, b, c]), 2), X == b, findall(Y-N, call_nth(member(Y, [a, b]), N), L), L == [a-1, b-2], \\+ call_nth(member(_, [a]), 2)")]
    [TestCase("findall(X, distinct(X, member(X, [a, b, a])), L), L == [a, b], findall(X, distinct(member(X, [a, a])), M), M == [a]")]
    [TestCase("findall(X-Y, order_by([desc(X)], member(X-Y, [1-a, 3-b, 1-c, 2-d])), L), L == [3-b, 2-d, 1-a, 1-c]")]
    [TestCase("findall(X-Y, order_by([asc(X), desc(Y)], member(X-Y, [1-a, 3-b, 1-c])), L), L == [1-c, 1-a, 3-b]")]
    [TestCase("findall(X-Y, limit(2, limit(5, (member(X, [a, b]), limit(1, member(Y, [1, 2]))))), L), L == [a-1, b-1]")]
    public void SomeOfTheSolutions(string goal) => Holds(goal).Is(true);

    [TestCase("subsumes_term(f(_), f(a)), \\+ subsumes_term(f(a), f(_)), subsumes_term(f(X, Y), f(Z, Z)), \\+ subsumes_term(f(X, X), f(Y, Z)), var(X)")]
    [TestCase("subsumes_term(X, f(Y)), var(X), \\+ subsumes_term(g(X, b), g(Y, Y)), subsumes_term(f(X, Y), f(X, a)), \\+ subsumes_term(f(X), f(g(X)))")]
    [TestCase("f(X, Y) =@= f(A, B), \\+ f(X, X) =@= f(A, B), f(X, X) \\=@= f(A, B), a =@= a, \\+ a =@= b")]
    [TestCase("T = f(X, Y, X), numbervars(T, 0, E), E == 2, T == f('$VAR'(0), '$VAR'(1), '$VAR'(0))")]
    [TestCase("findall(I-A, arg(I, f(a, b), A), L), L == [1-a, 2-b], arg(1, f(a), a), \\+ arg(3, f(a), _)")]
    [TestCase("compound_name_arguments(T, f, [a, b]), T == f(a, b), compound_name_arity(T, N, A), N == f, A == 2")]
    [TestCase("X = f(X), cyclic_term(X), acyclic_term(f(_, a)), \\+ cyclic_term(a)")]
    [TestCase("succ(X, 4), X == 3, succ(3, Y), Y == 4, \\+ succ(_, 0), plus(1, Z, 3), Z == 2, plus(1, 2, W), W == 3")]
    [TestCase("findall(X, limit(3, between(1, inf, X)), L), L == [1, 2, 3], between(1, inf, 100)")]
    [TestCase("findall(X, (member(X, [1, 2]) *-> true ; X = none), L), L == [1, 2], findall(X, (fail *-> true ; X = none), M), M == [none]")]
    [TestCase("findall(X-Y, (member(X, [1, 2]) *-> member(Y, [a, b]) ; Y = z), L), length(L, 4)")]
    public void Terms(string goal) => Holds(goal).Is(true);

    [TestCase("b_setval(v, 1), b_getval(v, X), X == 1, nb_setval(w, f(_)), nb_getval(w, Y), Y = f(a)")]
    [TestCase("b_setval(v, 1), (b_setval(v, 2), fail ; b_getval(v, X)), X == 1")]
    [TestCase("nb_setval(n, 0), forall(member(_, [a, b, c]), (nb_getval(n, X), Y is X + 1, nb_setval(n, Y))), nb_getval(n, Z), Z == 3")]
    [TestCase("b_setval(v, 1), nb_setval(v, 2), b_getval(v, X), X == 2")]
    [TestCase("flag(f, A, A + 1), flag(f, B, B + 1), flag(f, C, C), A == 0, B == 1, C == 2")]
    [TestCase("gensym(a, X), gensym(a, Y), X == a1, Y == a2, reset_gensym(a), gensym(a, Z), Z == a1")]
    public void State(string goal) => Holds(goal).Is(true);

    [Test]
    public void KeptGlobals_StayForTheNextQuery()
    {
        var engine = new PrologEngine();
        engine.Solve("nb_setval(k, [1, 2]), b_setval(b, 1).").Any().Is(true);
        engine.Solve("nb_getval(k, X), X == [1, 2].").Any().Is(true);
        Assert.Catch<PrologException>(() => engine.Solve("b_getval(b, _).").Any());
    }

    [TestCase("must_be(integer, 1), must_be(list, []), must_be(list(integer), [1, 2]), must_be(oneof([a, b]), a), must_be(between(1, 3), 2), must_be(boolean, true), must_be(callable, f(x)), must_be(positive_integer, 1)")]
    [TestCase("is_of_type(nonneg, 0), \\+ is_of_type(positive_integer, 0), \\+ is_of_type(integer, _), is_of_type(list(atom), [a])")]
    [TestCase("assertion(1 < 2), debug(topic, \"~w\", [x])")]
    [TestCase("option(a(X), [b(1), a(2)]), X == 2, option(c(Y), [a(1)], 9), Y == 9, option(a(Z), [a = 3]), Z == 3, select_option(a(W), [b(1), a(2)], R), W == 2, R == [b(1)]")]
    [TestCase("merge_options([a(1)], [a(2), b(3)], L), L == [a(1), b(3)]")]
    public void Checks(string goal) => Holds(goal).Is(true);

    [TestCase("must_be(integer, _)", "error(instantiation_error,_G1)")]
    [TestCase("must_be(integer, a)", "error(type_error(integer,a),_G1)")]
    [TestCase("must_be(nonneg, -1)", "error(domain_error(nonneg,-1),_G1)")]
    [TestCase("must_be(positive_integer, a)", "error(type_error(integer,a),_G1)")]
    [TestCase("must_be(between(1, 3), 4)", "error(domain_error(between(1,3),4),_G1)")]
    [TestCase("must_be(oneof([a]), b)", "error(domain_error(oneof([a]),b),_G1)")]
    [TestCase("must_be(boolean, 1)", "error(type_error(boolean,1),_G1)")]
    [TestCase("must_be(list, [a|_])", "error(instantiation_error,_G1)")]
    [TestCase("must_be(list, a)", "error(type_error(list,a),_G1)")]
    [TestCase("must_be(list(integer), [1, a])", "error(type_error(integer,a),_G1)")]
    [TestCase("must_be(nonsense, 1)", "error(existence_error(type,nonsense),_G1)")]
    [TestCase("assertion(1 > 2)", "assertion_failed(1>2)")]
    [TestCase("atom_length(X, _)", "error(instantiation_error,context(atom_length/2,_G1))")]
    [TestCase("X is foo + 1", "error(type_error(evaluable,foo/0),context((is)/2,_G1))")]
    [TestCase("maplist(nothing_like_it, [1])", "error(existence_error(procedure,nothing_like_it/1),nothing_like_it/1)")]
    [TestCase("throw(error(mine, _))", "error(mine,_G1)")]
    public void Errors(string goal, string expected) => ErrorOf(goal).Is(expected);

    [TestCase("X is 2 ** 10, X == 1024, Y is 2 ** 0.5, Y > 1.41, Y < 1.42, Z is 2 ** -1, Z == 0.5, W is 2 ^ -1, W == 0.5")]
    [TestCase("X is 4 / 2, X == 2, Y is 7 / 2, Y == 3.5, Z is -7 // 2, Z == -3, W is 4 / 2.0, W == 2.0")]
    [TestCase("X is msb(1000) + gcd(12, 18), X == 15, Y is lcm(4, 6), Y == 12, Z is popcount(255), Z == 8, W is powm(2, 10, 1000), W == 24")]
    [TestCase("X is copysign(2, -0.0), X == -2.0, Y is atan2(1, 1), Y > 0.785, Y < 0.786, Z is cot(1.0), Z > 0.642, Z < 0.643, W is log2(8), W == 3.0, V is log(2, 8), V > 2.99, V < 3.01")]
    [TestCase("X is inf, X > 10 ** 400, Y is min(3, inf), Y == 3, Z is inf + 1, Z == X, W is -inf, W < 0, -1 > W")]
    [TestCase("X is cputime, X >= 0, Y is random(10), Y >= 0, Y < 10, Z is random_float, Z > 0, Z < 1, E is e, E > 2.7")]
    [TestCase("divmod(17, 5, Q, R), Q == 3, R == 2, divmod(-17, 5, S, T), S == -4, T == 3")]
    [TestCase("nth_integer_root_and_remainder(2, 10, X, R), X == 3, R == 1, nth_integer_root_and_remainder(3, -27, Y, S), Y == -3, S == 0, nth_integer_root_and_remainder(2, 10 ** 40 + 1, Z, T), Z =:= 10 ** 20, T == 1")]
    [TestCase("random_between(1, 6, X), between(1, 6, X), random_member(Y, [a]), Y == a, random_permutation([1, 2, 3], P), msort(P, [1, 2, 3])")]
    [TestCase("set_random(seed(7)), X is random(1000000), set_random(seed(7)), Y is random(1000000), X == Y")]
    [TestCase("X = 1_000_000, X =:= 1000000, Y = 1e10, float(Y), Y =:= 10000000000, Z = 1.5e3, Z == 1500.0")]
    [TestCase("set_prolog_flag(iso, true), X is 4 / 2, X == 2.0, Y is 2 ** 3, Y == 8.0, catch(_ is 2 ^ -1, error(type_error(float, 2), _), true)")]
    [TestCase("format(atom(A), \"~w ~w\", [inf, x]), A == 'inf x', X is inf, format(atom(B), \"~w ~2f\", [X, X]), B == 'inf inf'")]
    public void Numbers(string goal) => Holds(goal).Is(true);

    [Test]
    public void ArithmeticFunctions_ArePredicatesOfTheProgram()
    {
        const string Program = ":- arithmetic_function(double/1). :- arithmetic_function(answer/0). double(X, Y) :- Y is X * 2. answer(42).";
        Holds("X is double(4) + 1, X == 9, Y is double(double(1 + 2)), Y == 12, double(3) =:= 6, Z is answer, Z == 42", Program).Is(true);
        ErrorOf("X is triple(4)", Program).Is("error(type_error(evaluable,triple/1),context((is)/2,_G1))");
    }

    [Test]
    public void ConditionalCompilation()
    {
        const string Program = """
            :- if(true).
            c(1).
            :- if(fail).
            c(2).
            :- elif(true).
            c(3).
            :- elif(true).
            c(4).
            :- else.
            c(5).
            :- endif.
            :- else.
            c(6).
            :- if(never_called).
            c(7).
            :- endif.
            :- endif.
            c(8).
            """;
        Holds("findall(X, c(X), L), L == [1, 3, 8]", Program).Is(true);
        Assert.Catch<PrologException>(() => new PrologEngine().Consult(":- if(true). c(1)."));
        Assert.Catch<PrologException>(() => new PrologEngine().Consult(":- endif."));
    }

    [Test]
    public void Expansion()
    {
        Holds("findall(X, g(X), L), L == [1, 2], \\+ catch(gen(_), _, fail)", "term_expansion(gen(N), [g(N), g(M)]) :- M is N + 1. gen(1).").Is(true);
        Holds("findall(X, g(X), L), L == [1]", "term_expansion(skip(_), []). skip(1). g(1). skip(2).").Is(true);
        Holds("t", "goal_expansion(twice(X), (X, X)). t :- twice(true).").Is(true);
        Holds("t(1, X), X == 2, clause(t(_, _), B), B = (_ is _)", "goal_expansion(inc(X, Y), Y is X + 1). t(A, B) :- inc(A, B).").Is(true);
        Holds("t(L), L == [1, 2]", "goal_expansion(old(X), new(X)). new(1). new(2). t(L) :- findall(X, (true, old(X)), L).").Is(true);
        Holds("phrase(ab, `ab`)", "term_expansion(two(N, A, B), (N --> [A, B])). two(ab, 0'a, 0'b).").Is(true);
    }

    [Test]
    public void Grammars()
    {
        const string Program = """
            greeting --> "hello", spaces, name.
            spaces --> " ", spaces.
            spaces --> [].
            name --> "world" | "prolog".
            look(C), [C] --> [C].
            peek(C) --> look(C), "ab".
            """;
        Holds("phrase(greeting, \"hello   prolog\"), phrase(greeting, `hello world`), \\+ phrase(greeting, \"hello you\")", Program).Is(true);
        Holds("phrase(name, \"world!\", R), R == `!`", Program).Is(true);
        Holds("phrase(peek(C), `ab`), C == 0'a", Program).Is(true);
    }

    // A program may have its own predicate by the name of one of the library, and the library goes on working.
    [Test]
    public void AProgram_CanReplaceALibraryPredicate()
    {
        const string Program = """
            append(mine, mine, mine).
            memberchk(_, _) :- fail.
            maplist_(_, _) :- throw(called).
            sum_list(_, mine).
            flatten(X, X).
            writeln(X) :- nb_setval(written, X).
            """;
        Holds("append(X, Y, Z), X == mine, Y == mine, Z == mine, flatten([[a]], L), L == [[a]], sum_list([1], S), S == mine, writeln(a), nb_getval(written, a)", Program).Is(true);
        Holds("union([1], [1, 2], U), U == [1, 2], append([[a], [b]], L), L == [a, b], maplist([X]>>(X > 0), [1]), aggregate_all(sum(X), member(X, [1, 2]), S), S == 3", Program).Is(true);
    }

    [TestCase("retract((maplist(_, _) :- _))")]
    [TestCase("abolish(foldl/4)")]
    [TestCase("retractall(subtract(_, _, _))")]
    public void TheLibrary_CannotBeChanged(string goal) => ErrorOf(goal).StartsWith("error(permission_error(modify,static_procedure,", StringComparison.Ordinal).Is(true);

    [Test]
    public void TheLibrary_IsNotListedAsTheProgram()
    {
        OutputOf("listing").Is("");
        Holds("current_predicate(maplist/_)").Is(false);
        Holds("findall(X, current_predicate(X), L), L == [foo/1]", "foo(1).").Is(true);
    }

    [Test]
    public void PredicateProperties()
    {
        Holds("predicate_property(foo(_), number_of_clauses(N)), N == 1, predicate_property(foo(_), static), \\+ predicate_property(foo(_), dynamic), \\+ predicate_property(bar(_), defined)", "foo(1).").Is(true);
        Holds("predicate_property(foo(_), dynamic), assertz(bar(1)), predicate_property(bar(_), dynamic), predicate_property(append(_, _, _), built_in)", ":- dynamic(foo/1).").Is(true);
        Holds("current_predicate(foo, H), H = foo(_)", "foo(1).").Is(true);
    }

    [Test]
    public void Messages()
    {
        OutputOf("print_message(error, format(\"~w is wrong\", [x])), print_message(warning, odd(1)), print_message(silent, no)").Is("ERROR: x is wrong\nWarning: odd(1)\n");
        OutputOf("portray_clause(f(X, Y, X)), portray_clause((a(X) :- b(X), \\+ c))").Is("f(A,_,A).\na(A) :-\n    b(A),\n    \\+c.\n");
    }

    [Test]
    public void LibrariesOfOtherSystems_AreThereOrMissed()
    {
        Holds("maplist(=(1), [1])", ":- module(m, [a/1]). :- use_module(library(lists)). :- use_module(library(apply), [maplist/2]). :- ensure_loaded(library(aggregate)). :- set_prolog_flag(double_quotes, codes).").Is(true);
        ErrorOf("use_module(library(clpfd))").Is("error(existence_error(source_sink,library(clpfd)),context(use_module/1,_G1))");
    }
}
