namespace CSProlog.Syntax.Test;

// Rational numbers, as section 4.27.2.2 of the manual of SWI-Prolog has them.
public class RationalTest
{
    private static string First(string query)
    {
        var engine = new PrologEngine();
        engine.Consult("p(1r3, third). p(2r4, half). p(0.5, float). p(1, one).");
        try
        {
            return engine.Solve(query).FirstOrDefault()?.ToString() ?? "false";
        }
        catch (PrologException e)
        {
            return engine.FormatTerm(e.ErrorTerm);
        }
    }

    [TestCase("X = 2r4", "X = 1r2")]
    [TestCase("X = 4r2, integer(X)", "X = 2")]
    [TestCase("X = -1r3, Y is -X", "X = -1r3, Y = 1r3")]
    [TestCase("X = f(1 - -1r3, 2 ^ (-1r3))", "X = f(1- -1r3,2^ -1r3)")]
    [TestCase("X = 1r0", "error(syntax_error(illegal_number),_G1)")]
    [TestCase("X = 1_000r3", "X = 1000r3")]
    [TestCase("X = 1 rdiv 3", "X = 1 rdiv 3")]
    [TestCase("atom_number('-4r6', X)", "X = -2r3")]
    [TestCase("atom_number(A, 1r3)", "A = '1r3'")]
    [TestCase("number_codes(X, [0'1, 0'r, 0'0])", "error(syntax_error(illegal_number),context(number_codes/2,_G1))")]
    [TestCase("atom_length(1r3, L)", "L = 3")]
    [TestCase("term_to_atom(T, 'f(1r3)')", "T = f(1r3)")]
    public void ReadAndWritten(string query, string expected) => First(query).Is(expected);

    [TestCase("X is 1 rdiv 3 + 1r6", "X = 1r2")]
    [TestCase("X is 1r3 * 3", "X = 1")]
    [TestCase("X is 1r3 - 1", "X = -2r3")]
    [TestCase("X is 4 / 2r3", "X = 6")]
    [TestCase("X is 1r3 / 0", "error(evaluation_error(zero_divisor),context((is)/2,_G1))")]
    [TestCase("X is 1 rdiv 0", "error(evaluation_error(zero_divisor),context((is)/2,_G1))")]
    [TestCase("X is 0.5 rdiv 2", "error(type_error(rational,0.5),context((is)/2,_G1))")]
    [TestCase("X is 1r3 + 0.5", "X = 0.8333333333333333")]
    [TestCase("X is 1 / 3", "X = 0.3333333333333333")]
    [TestCase("X is 2r3 ^ 3", "X = 8r27")]
    [TestCase("X is 2r3 ** -3", "X = 27r8")]
    [TestCase("X is 2 ** -1", "X = 0.5")]
    [TestCase("X is 4 ** 1r2", "X = 2.0")]
    [TestCase("X is rational(0.25)", "X = 1r4")]
    [TestCase("X is rational(0.1)", "X = 3602879701896397r36028797018963968")]
    [TestCase("X is rationalize(0.1)", "X = 1r10")]
    [TestCase("X is rationalize(-3.0)", "X = -3")]
    [TestCase("X is numerator(4r6) * 10 + denominator(4r6)", "X = 23")]
    [TestCase("X = [A,B,C,D], A is floor(-7r3), B is ceiling(-7r3), C is truncate(-7r3), D is round(-5r2)", "X = [-3,-2,-2,-3], A = -3, B = -2, C = -2, D = -3")]
    [TestCase("X is integer(5r2)", "X = 3")]
    [TestCase("X is abs(-1r3) + sign(-1r3)", "X = -2r3")]
    [TestCase("X is max(1r3, 0.2)", "X = 1r3")]
    [TestCase("X is float(1r3)", "X = 0.3333333333333333")]
    [TestCase("X is float((10 ** 400 + 1) rdiv 10 ** 399)", "X = 10.0")]
    [TestCase("X is 7 mod 1r3", "error(type_error(integer,1r3),context((is)/2,_G1))")]
    [TestCase("X is inf + 1r3", "X = inf")]
    [TestCase("sum_list([1r3, 1r6, 1r2], X)", "X = 1")]
    public void Arithmetic(string query, string expected) => First(query).Is(expected);

    [TestCase("rational(1r3), rational(2), \\+ rational(0.5), \\+ integer(1r3), number(1r3), atomic(1r3), \\+ float(1r3)", "true")]
    [TestCase("rational(4r6, N, D)", "N = 2, D = 3")]
    [TestCase("rational(4, N, D)", "N = 4, D = 1")]
    [TestCase("must_be(rational, 1r3)", "true")]
    [TestCase("must_be(rational, 0.5)", "error(type_error(rational,0.5),_G1)")]
    [TestCase("1r2 =:= 0.5, 1r2 \\== 0.5, 1r2 \\= 0.5, 1r2 = 2r4", "true")]
    [TestCase("1r3 > 0.3333333333333333", "true")]
    [TestCase("1r3 < inf", "true")]
    [TestCase("msort([1r2, 0.5, 1, 1r3, 0, c, X], L)", "L = [X,0,1r3,0.5,1r2,1,c]")]
    [TestCase("p(1r2, X)", "X = half")]
    [TestCase("p(1r4, X)", "false")]
    [TestCase("findall(X, distinct(X, member(X, [1r2, 2r4, 1r3])), L)", "L = [1r2,1r3]")]
    [TestCase("length(L, 1r2)", "error(type_error(integer,1r2),context(length/2,_G1))")]
    [TestCase("format(atom(A), '~4f ~w ~q ~2e', [1r3, 1r3, -1r3, 2r3])", "A = '0.3333 1r3 -1r3 6.67e-01'")]
    public void AsTerms(string query, string expected) => First(query).Is(expected);
}
