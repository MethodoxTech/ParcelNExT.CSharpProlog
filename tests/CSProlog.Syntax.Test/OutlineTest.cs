namespace CSProlog.Syntax.Test;

/// <summary>
/// A program read without running it, and what a host asks an engine that it keeps.
/// </summary>
public class OutlineTest
{
    private static string[] Names(PrologOutline outline) => [.. outline.Definitions.Select(definition => $"{definition.Name}/{definition.Arguments.Count}")];

    [Test]
    public void AnOutline_HasWhatAProgramDefines_AndRunsNothing()
    {
        var outline = PrologSyntax.Outline("""
            :- module(family, [ancestor/2]).
            :- use_module(library(clpfd)).
            :- dynamic seen/1, count/1.
            :- dynamic([kept/2]).
            :- initialization(loop).
            :- loop.
            loop :- loop.
            :- op(700, xfx, likes).

            john likes mary.
            ancestor(X, Y) :- parent(X, Y).
            size(X), X > 3 => true.
            greeting --> [hello], name.
            older(X, Y) :- X #> Y.
            other:thing(1).
            """);
        Names(outline).Is("seen/1", "count/1", "kept/2", "loop/0", "likes/2", "ancestor/2", "size/1", "greeting/2", "older/2", "thing/1");
        outline.Definitions.Single(definition => definition.Name == "ancestor").Line.Is(11);
        outline.Missing.Count.Is(0);
    }

    [Test]
    public void AnOutline_HasTheNamesOfTheArguments_WhereAClauseHasOne()
    {
        var outline = PrologSyntax.Outline("child(tom, _, 3).\nchild(Name, _Mother, f(X)).\nchild(Other, Mother, Age) :- true.\nparent(tom, bob).");
        outline.Definitions[0].Arguments.Is("Name", "Mother", "Age");
        Assert.That(outline.Definitions[1].Arguments, Is.EqualTo(new string?[] { null, null }));
    }

    [Test]
    public void AnOutline_ReadsBothPartsOfACondition_WithoutAskingIt()
        => Names(PrologSyntax.Outline(":- if(loop).\na.\n:- elif(loop).\nb.\n:- else.\nc.\n:- endif.\nloop :- loop.")).Is("a/0", "b/0", "c/0", "loop/0");

    [Test]
    public void AnOutline_SaysWhichLibrariesAreNotThere()
        => PrologSyntax.Outline(":- use_module(library(lists)).\n:- use_module(library(http/json)).\n:- ensure_loaded(facts).").Missing.Is(new PrologMissingLibrary("library(http/json)", 2), new PrologMissingLibrary("facts", 3));

    [Test]
    public void AnOutline_HasTheComments_AndNotWhatOnlyLooksLikeOne()
    {
        var outline = PrologSyntax.Outline("%! a(?X) is nondet.\r\n%  Says.\na('% no'). % yes\n/* two\n   lines */\nb(\"/* no */\", 0'%).\n% last");
        outline.Comments.Is(new("%! a(?X) is nondet.", 1), new("%  Says.", 2), new("% yes", 3), new("/* two\n   lines */", 4), new PrologComment("% last", 7));
    }

    [Test]
    public void AnOutline_SaysWhereAMistakeIs()
    {
        var error = Assert.Throws<PrologSyntaxException>(() => PrologSyntax.Outline("a.\nb c."))!;
        (error.Line, error.Column).Is((2, 3));
    }

    [TestCase("true", false)]
    [TestCase("member(X, [1, 2])", false)]
    [TestCase("b_setval(k, 1)", false)]
    [TestCase("assertz(fact(1))", true)]
    [TestCase("retract(known(1))", true)]
    [TestCase("retractall(known(_))", true)]
    [TestCase("abolish(known/1)", true)]
    [TestCase("nb_setval(k, 1)", true)]
    [TestCase("gensym(g, _)", true)]
    [TestCase("flag(f, _, 1)", true)]
    [TestCase("set_random(seed(1))", true)]
    [TestCase("op(700, xfx, likes)", true)]
    [TestCase("set_prolog_flag(double_quotes, codes)", true)]
    [TestCase("use_module(library(clpfd))", true)]
    public void TheRevision_TellsWhetherAQueryLeftSomething(string query, bool isChanged)
    {
        var engine = new PrologEngine();
        engine.Consult(":- dynamic known/1.\nknown(1).");
        var revision = engine.Revision;
        engine.Solve(query).Any().IsTrue();
        (engine.Revision != revision).Is(isChanged);
    }

    [Test]
    public void AnOutline_ReadsAQuery_WithTheOperatorsOfTheProgram()
    {
        const string Query = "X likes mary";
        PrologSyntax.Outline(":- op(700, xfx, likes).\njohn likes mary.").ReadTerm(Query).IsInstanceOf<Compound>().Name.Is("likes");
        Assert.Throws<PrologSyntaxException>(() => PrologSyntax.Outline("a.").ReadTerm(Query));
    }

    [Test]
    public void Variables_AreFoundWithoutReadingTheTerm()
    {
        const string Text = "X likes f(_Y, 'No', \"No\", 0'N) , X unknown _ % No";
        var variables = PrologSyntax.FindVariables(Text);
        variables.Select(variable => variable.Name).Is("X", "_Y", "X", "_");
        variables.All(variable => Text[variable.Start..].StartsWith(variable.Name, StringComparison.Ordinal)).IsTrue();
        Assert.Throws<PrologSyntaxException>(() => PrologSyntax.FindVariables("f('X)"));
    }

    [Test]
    public void ATerm_IsReadWithTheOperatorsOfTheEngine()
    {
        var engine = new PrologEngine();
        engine.Consult(":- op(700, xfx, likes).");
        engine.FormatTerm(engine.ReadTerm("john likes 'Mary'")).Is("john likes 'Mary'");
        Assert.Throws<PrologSyntaxException>(() => engine.ReadTerm("john 'Mary'"));
    }

    private const string Family = """
        :- use_module(library(clpfd)).
        :- dynamic seen/1.
        :- multifile extra/2.
        :- table reach/2.
        parent(tom, bob).
        greeting --> [hello].
        note(X) :- assertz(noted(X)), assertz((kept(X, Y) :- parent(X, Y))).
        """;

    // Whatever a goal calls that would be an existence_error, and nothing that would not.
    [TestCase("parent(X, bob)", "")]
    [TestCase("parnet(X, bob)", "parnet/2")]
    [TestCase("parent(X)", "parent/1")]
    [TestCase("reach(X, Y)", "reach/2")]
    [TestCase("seen(X), extra(X, Y), noted(X), kept(X, Y)", "")]
    [TestCase("X #> 3, append(X, Y, [1]), atom_length(abc, N), dif(X, Y), listing", "")]
    [TestCase("\\+ a, ( b -> c ; d ), ( e *-> f ; g ), once(h), forall(i, j), a", "a/0 b/0 c/0 d/0 e/0 f/0 g/0 h/0 i/0 j/0")]
    [TestCase("findall(X, a(X), L), setof(X, Y ^ b(X, Y), M), aggregate_all(count, c, N), aggregate_all(max(X), X, d(X), O), limit(3, e)", "a/1 b/2 c/0 d/1 e/0")]
    [TestCase("catch(a, b, c), setup_call_cleanup(d, e, f), lists:g(X), tnot(h)", "a/0 c/0 d/0 e/0 f/0 g/1 h/0")]
    [TestCase("maplist(parent(tom), L), maplist(a, L), foldl(b(1), L, 0, X), include(c, L, M), call(d(1), 2, 3)", "a/1 b/4 c/1 d/3")]
    [TestCase("maplist([X]>>a(X), L), maplist([X]>>b(X), L, M), maplist(\\X^c(X), L), maplist([X, Y]>>( parent(X, Y) ; d ), L, M)", "a/1 b/2 \\/2 d/0")]
    [TestCase("phrase(greeting, L), phrase(farewell(X), L, R), phrase(([a], b), L)", "farewell/3")]
    [TestCase("X = parnet(tom), call(X), Y", "")]
    public void AnOutline_KnowsWhatAGoalCalls_ThatIsNowhere(string goal, string expected)
    {
        var outline = PrologSyntax.Outline(Family);
        string.Join(' ', outline.FindUndefined(outline.ReadTerm(goal)).Select(static name => $"{name.Name}/{name.Arity}")).Is(expected);
    }

    // What such a program defines, only running it can tell.
    [TestCase("term_expansion(X, [X, a]).")]
    [TestCase("load(X) :- assertz(X).")]
    [TestCase(":- initialization(consult(other)).")]
    [TestCase("load(X, Y) :- X =.. [f|Y], ( Y = [] -> true ; assertz((X :- true)) ).")]
    public void AnOutline_SaysNothingOfAProgramThatMakesItsPredicates(string program)
    {
        var outline = PrologSyntax.Outline(program);
        outline.FindUndefined(outline.ReadTerm("nowhere(1)")).Count.Is(0);
    }
}
