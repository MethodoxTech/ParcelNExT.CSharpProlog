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
}
