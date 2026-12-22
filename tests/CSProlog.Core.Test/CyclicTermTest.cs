using static CSProlog.Test.TestTerms;

namespace CSProlog.Test;

public class CyclicTermTest
{
    [Test]
    // The value goes round once, and ends in the variable that it is the value of.
    public void CyclicSolution_EndsInItsOwnVariable()
    {
        var engine = new PrologEngine();
        var x = new Var("X");
        engine.Solve(C("=", x, C("f", x))).Single()[x].Is(C("f", x));
        var l = new Var("L");
        engine.Solve(C("=", l, C(".", A("a"), l))).Single()[l].Is(C(".", A("a"), l));
    }

    // The ball holds the cyclic term, so catch/3 cannot copy it as it copies other balls.
    [Test]
    public void TheErrorAboutACyclicTerm_CanBeCaught()
    {
        var engine = new PrologEngine();
        var (x, y) = (new Var("X"), new Var("Y"));
        var catcher = C("error", C("type_error", A("acyclic_term"), new Var("_")), new Var("_"));
        var query = And(C("=", x, C("f", x)), C("catch", C("copy_term", x, y), catcher, A("true")));
        engine.Solve(C("\\+", C("\\+", query))).Count().Is(1);
    }

    [Test]
    public void SharedSubterms_AreNotCyclic()
    {
        var engine = new PrologEngine();
        var (x, y) = (new Var("X"), new Var("Y"));
        engine.Solve(And(C("=", x, C("g", y, y)), C("=", y, C("f", A("a"))))).Single()[x]
            .Is(C("g", C("f", A("a")), C("f", A("a"))));
    }

    [Test]
    public void UnifyWithOccursCheck()
    {
        var engine = new PrologEngine();
        var (x, y) = (new Var("X"), new Var("Y"));
        engine.Solve(C("unify_with_occurs_check", x, C("f", x))).Count().Is(0);
        engine.Solve(C("unify_with_occurs_check", x, C("f", y))).Single()[x].IsInstanceOf<Compound>();
        engine.Solve(C("unify_with_occurs_check", C("f", x, A("a")), C("f", I(1), A("a")))).Single()[x].Is(I(1));
    }
}
