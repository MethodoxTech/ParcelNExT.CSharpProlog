namespace CSProlog.Syntax.Test;

// library(clpq) and library(clpr). The first questions are those of their manuals, at SWI-Prolog's and at SICStus Prolog's, with the answers given there.
public class ClpqTest
{
    private const string Program = """
        :- use_module(library(clpq)).
        between_two(X, Z) :- {X < Y, Y < Z}.
        mortgage(P, T, I, B, MP) :- {T = 1, B + MP = P * (1 + I)}.
        mortgage(P, T, I, B, MP) :- {T > 1, P1 = P * (1 + I) - MP, T1 = T - 1}, mortgage(P1, T1, I, B, MP).
        """;

    private static string First(string query, string library = "clpq")
    {
        var engine = new PrologEngine();
        engine.Consult(Program.Replace("clpq", library, StringComparison.Ordinal));
        try
        {
            return engine.Solve(query).FirstOrDefault()?.ToString() ?? "false";
        }
        catch (PrologException e)
        {
            return engine.FormatTerm(e.ErrorTerm);
        }
    }

    [TestCase("{2*X+Y =< 16, X+2*Y =< 11, X+3*Y =< 15, Z = 30*X+50*Y}, sup(Z, Sup)", "Sup = 310, {Z=30*X+50*Y}, {2*X+Y=<16}, {X+2*Y=<11}, {X+3*Y=<15}")]
    [TestCase("{2*X+Y =< 16, X+2*Y =< 11, X+3*Y =< 15, Z = 30*X+50*Y}, sup(Z, _, [X,Y], Vertex)", "Vertex = [7,2], {Z=30*X+50*Y}, {2*X+Y=<16}, {X+2*Y=<11}, {X+3*Y=<15}")]
    [TestCase("{2*X+Y =< 16, X+2*Y =< 11, X+3*Y =< 15, Z = 30*X+50*Y}, maximize(Z)", "X = 7, Y = 2, Z = 310")]
    [TestCase("{X >= Y+Z, Y > 1, Z > 1}, bb_inf([Y,Z], X, Inf)", "Inf = 4, {Y>1}, {Z>1}, {X-Y-Z>=0}")]
    [TestCase("{X >= Y+Z, Y > 1, Z > 1}, bb_inf([Y,Z], X, Inf, Vertex)", "Inf = 4, Vertex = [2,2], {Y>1}, {Z>1}, {X-Y-Z>=0}")]
    [TestCase("{A =< 4}, entailed(A =\\= 5)", "{A=<4}")]
    [TestCase("{A =< 4}, entailed(A =\\= 3)", "false")]
    [TestCase("{A+B =< 10, A >= 4}, dump([B], [X], Cs)", "Cs = [X=<6], {A>=4}, {A+B=<10}")]
    [TestCase("{X+Y >= 1}, copy_term(X, C, Gs)", "Gs = [{C+_G1>=1}], {X+Y>=1}")]
    [TestCase("{X+Y >= 1}, dump([X], [x], L)", "L = [], {X+Y>=1}")]
    [TestCase("{X = 1}, dump([X], [Y], L)", "error(uninstantiation_error(1),context(dump/3,_G1))")]
    public void TheManuals(string query, string expected) => First(query).Is(expected);

    [TestCase("{X >= 3, X =< 3}", "X = 3")]
    [TestCase("{X > 3, X =< 3}", "false")]
    [TestCase("{X >= 3, X =\\= 3}", "{X>3}")]
    [TestCase("{X =\\= 3}, X = 3", "false")]
    [TestCase("{X >= 1}, {Y >= X}, {Y =< 1}", "X = 1, Y = 1")]
    [TestCase("{X > Y, Y > Z, Z > X}", "false")]
    [TestCase("{2*X + 3*Y = 12, X - Y = 1}", "X = 3, Y = 2")]
    [TestCase("{3*X = 1}", "X = 1r3")]
    [TestCase("{X = 0.1 + 0.2}", "X = 3r10")]
    [TestCase("{X = Y}", "X = Y")]
    [TestCase("{X = Y + 1, Y = X - 1}", "{Y=X-1}")]
    [TestCase("{X > Y}, X = Y", "false")]
    [TestCase("{X - Y = 1}, {A + B = 3}, X = A, Y = B", "X = 2, Y = 1, A = 2, B = 1")]
    [TestCase("{X >= 0, Y >= 0, X + Y =< 10, X =< 20}", "{X>=0}, {Y>=0}, {X+Y=<10}")]
    [TestCase("{X > 3}, inf(X, I)", "I = 3, {X>3}")]
    [TestCase("{X > 3}, sup(X, _)", "false")]
    [TestCase("{X > 3}, minimize(X)", "false")]
    [TestCase("{X >= 3}, minimize(X)", "X = 3")]
    [TestCase("{X ; X > 1}", "error(instantiation_error,context('clpq:{}'/1,_G1))")]
    [TestCase("{(X = 1 ; X = 2), X > 1}", "X = 2")]
    [TestCase("{X > 3}, X = a", "error(type_error(rational,a),_G1)")]
    [TestCase("{foo(X) = 1}", "error(domain_error(clpq_expression,foo(_G1)),context({}/1,_G2))")]
    [TestCase("{X >> 1}", "error(domain_error(clpq_constraint,_G1>>1),context({}/1,_G2))")]
    [TestCase("{X > 1 ; X < 0}, X = -3", "X = -3")]
    [TestCase("{X > 1}, ( {X > 5}, fail ; true )", "{X>1}")]
    [TestCase("{X > 1}, \\+ {X < 0}, {X < 2}", "{X>1}, {X<2}")]
    [TestCase("{X > 1}, copy_term(X, Y), Y = 2, X = 3", "X = 3, Y = 2")]
    [TestCase("{X > 1}, freeze(X, Y = found), {X =< 5, 2*X >= 10}", "X = 5, Y = found")]
    [TestCase("{X > 1}, X = Y, {Y < 1}", "false")]
    [TestCase("{X > 1}, X = Y, Z = Y, {Z =< 5}", "X = Z, Y = Z, {Z>1}, {Z=<5}")]
    public void WhatLinearConstraintsComeTo(string query, string expected) => First(query).Is(expected);

    // A variable that only a rule has is not in the answer, and what it means for the others is.
    [TestCase("between_two(X, Z)", "{X-Z<0}")]
    [TestCase("between_two(1, Z)", "{Z>1}")]
    [TestCase("between_two(3, 2)", "false")]
    [TestCase("mortgage(P, 3, 1r100, 0, MP)", "{MP=1030301r3030100*P}")]
    [TestCase("mortgage(1000, 3, 1r100, B, 300)", "B = 121271r1000")]
    [TestCase("mortgage(1000, T, 1r100, 0, 10303010r30301)", "T = 3")]
    public void AnswersNameWhatWasAskedFor(string query, string expected) => First(query).Is(expected);

    // What is not linear waits until it is.
    [TestCase("{X * Y = 12, X = 3}", "X = 3, Y = 4")]
    [TestCase("{X * Y = 12}, X = 5", "X = 5, Y = 12r5")]
    [TestCase("{X * Y = 12}", "{X*Y=12}")]
    [TestCase("{X * Y - Y * X = Z}", "Z = 0")]
    [TestCase("{X = 6 / Y}, Y = 4", "X = 3r2, Y = 4")]
    [TestCase("{3 = 6 / Y}", "Y = 2")]
    [TestCase("{X = 1 / Y}, Y = 0", "false")]
    [TestCase("{X = 1 / 0}", "false")]
    [TestCase("{X * X = 4}", "{X^2=4}")]
    [TestCase("{X * X = 4, X > 0}", "X = 2")]
    [TestCase("{X * X = 2}", "false")]
    [TestCase("{X ^ 3 = -27}", "X = -3")]
    [TestCase("{X * X - 5 * X + 6 = 0}, {X > 5r2}", "X = 3")]
    [TestCase("{X = abs(Y), Y =< -2}", "{Y= -X}, {X>=2}")]
    [TestCase("{X = abs(Y)}, Y = -7", "X = 7, Y = -7")]
    [TestCase("{abs(X) =< 0}", "X = 0")]
    [TestCase("{X = max(A, B), A > B + 1}", "X = A, {A-B>1}")]
    [TestCase("{X = min(3, A)}, A = 1", "X = 1, A = 1")]
    [TestCase("{max(A, B) =< 3}", "{_G1=<3}, {A-_G1=<0}, {B-_G1=<0}, {_G1=max(A,B)}")]
    [TestCase("{8 = 2 ^ N}", "N = 3")]
    [TestCase("{X = 2 ^ N}, N = -2", "X = 1r4, N = -2")]
    [TestCase("{X = sin(0) + cos(0)}", "X = 1")]
    public void WhatWaits(string query, string expected) => First(query).Is(expected);

    [TestCase("{X > 3}", "{X>3.0}")]
    [TestCase("{2*A + 3*B =< 16}", "{A+1.5*B=<8.0}")]
    [TestCase("{3*X = 1}, {Y = 3*X}", "X = 0.3333333333333333, Y = 1.0")]
    [TestCase("{X >= 0.1, X =< 0.1}", "X = 0.1")]
    [TestCase("{X * X = 2, X > 0}, {Y = X * X}", "X = 1.4142135623730951, Y = 2.0")]
    [TestCase("{X = 2 ^ 0.5}, {X * X = 2}", "X = 1.4142135623730951")]
    [TestCase("{X = 2 ^ 0.5}, {X * X = 2.001}", "false")]
    [TestCase("X = 5, {X > 3}", "X = 5")]
    [TestCase("mortgage(999, 3, 0.01, 0, MP)", "MP = 339.6820893699878")]
    [TestCase("{X = 1}, {Y = X + 1}, clp_type(Y, _)", "false")]
    [TestCase("{X > 1}, clp_type(X, T)", "T = clpr, {X>1.0}")]
    public void OverTheReals(string query, string expected) => First(query, "clpr").Is(expected);

    [Test]
    public void BothLibraries_AreThereAtOnce()
    {
        var engine = new PrologEngine();
        engine.Consult(":- use_module(library(clpq)). :- use_module(library(clpr)).");
        engine.Solve("clpr:{Ar+Br=10}, Ar=Br, clpq:{Aq+Bq=10}, Aq=Bq, {X = 1}").First().ToString().Is("Ar = 5.0, Br = 5.0, Aq = 5, Bq = 5, X = 1.0");
    }

    [Test]
    public void WithoutTheLibrary_BracesAreNoPredicate()
        => Assert.Throws<PrologException>(static () => new PrologEngine().Solve("{X > 1}").Any());
}
