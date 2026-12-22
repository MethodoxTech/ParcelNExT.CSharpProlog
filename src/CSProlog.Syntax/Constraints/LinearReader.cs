using System.Numerics;

namespace CSProlog;

/// <summary>
/// Reads the constraints of <c>{}/1</c>. What is not linear gets a variable of its own and a rule that waits.
/// </summary>
internal sealed class LinearReader(LinearNet net)
{
    private PredicateContext Context => net.Context;

    // Adds a comparison, or several with commas between.
    public bool Post(Term constraint)
    {
        while (true)
        {
            var resolved = this.Context.Resolve(constraint);
            if (resolved is not Compound { Name: ",", ArgumentSpan: [var first, var rest] })
            {
                return this.PostOne(resolved);
            }
            if (!this.Post(first))
            {
                return false;
            }
            constraint = rest;
        }
    }

    // What a comparison says: that the first form compares with zero.
    public (Polynomial Difference, LinearRelation Relation) ReadComparison(Term constraint)
    {
        var resolved = this.Context.Resolve(constraint);
        if (resolved is Compound { ArgumentSpan: [var left, var right] } comparison)
        {
            (LinearRelation Relation, bool IsTurned)? kind = comparison.Name switch
            {
                "=" or "=:=" => (LinearRelation.Equal, false),
                "=\\=" => (LinearRelation.NotEqual, false),
                "=<" or "<=" => (LinearRelation.AtMost, false),
                "<" => (LinearRelation.Below, false),
                ">=" => (LinearRelation.AtMost, true),
                ">" => (LinearRelation.Below, true),
                _ => null,
            };
            if (kind is { } known)
            {
                return (Polynomial.Add(this.Read(left), this.Read(right), -1).Times(known.IsTurned ? -1 : 1), known.Relation);
            }
        }
        throw resolved is Var ? PrologErrors.InstantiationError() : PrologErrors.DomainError(net.Module + "_constraint", this.Context.ResolveDeep(resolved));
    }

    // An expression that has to be linear by now, over the open variables.
    public LinearForm ReadLinear(Term expression)
    {
        var value = this.Read(expression);
        if (!net.Settle())
        {
            throw PrologErrors.EvaluationError("undefined");
        }
        return value.Substitute(column => net.Store.Forms[column]).ToLinear() ?? throw PrologErrors.InstantiationError();
    }

    private bool PostOne(Term constraint)
    {
        var (difference, relation) = this.ReadComparison(constraint);
        return net.Post(difference, relation);
    }

    private Polynomial Read(Term expression)
    {
        // Long sums go on to the left. The terms that are still to be read, and whether each is subtracted.
        var pending = new Stack<(Term Term, bool IsMinus)>();
        var sum = Polynomial.Of(Fraction.Zero);
        pending.Push((expression, false));
        while (pending.TryPop(out var next))
        {
            switch (this.Context.Resolve(next.Term))
            {
                case Compound { Name: "+" or "-", ArgumentSpan: [var left, var right] } both:
                    pending.Push((right, next.IsMinus != (both.Name == "-")));
                    pending.Push((left, next.IsMinus));
                    break;
                case Compound { Name: "-", ArgumentSpan: [var negated] }:
                    pending.Push((negated, !next.IsMinus));
                    break;
                case Compound { Name: "+", ArgumentSpan: [var same] }:
                    pending.Push((same, next.IsMinus));
                    break;
                case var term:
                    sum = Polynomial.Add(sum, this.ReadProduct(term), next.IsMinus ? -1 : 1);
                    break;
            }
        }
        return sum;
    }

    private Polynomial ReadProduct(Term term)
    {
        if (!DeepRecursion.HasRoom())
        {
            return DeepRecursion.Continue((this, term), static state => state.Item1.ReadProduct(state.term));
        }
        switch (term)
        {
            case Var variable:
                return Polynomial.OfColumn(net.ColumnOf(variable));
            case Integer or Rational or Float:
                return Polynomial.Of(LinearNet.ValueOf(term)!.Value);
            case Atom { Name: "pi" or "e" }:
                return Polynomial.Of(LinearNet.Rounded(Arithmetic.Evaluate(this.Context, term).ToDouble()));
            case Compound { Name: "*", ArgumentSpan: [var x, var y] }:
                return this.Read(x) * this.Read(y);
            case Compound { Name: "/" or "rdiv", ArgumentSpan: [var x, var y] }:
                return this.Divide(this.Read(x), this.Read(y));
            case Compound { Name: "^" or "**" or "pow" or "exp", ArgumentSpan: [var x, var y] }:
                var (basis, exponent) = (this.Read(x), this.Read(y));
                return exponent.Constant is { IsInteger: true, Sign: >= 0 } power && power.Numerator <= int.MaxValue ? basis.Power((int)power.Numerator) : this.Function("^", basis, exponent);
            case Compound { Name: "abs", ArgumentSpan: [var x] }:
                return this.Limit("abs", isAbove: true, this.Read(x), null);
            case Compound { Name: "min" or "max", ArgumentSpan: [var x, var y] } function:
                return this.Limit(function.Name, function.Name == "max", this.Read(x), this.Read(y));
            case Compound { Name: "sin" or "cos" or "tan" or "exp", ArgumentSpan: [var x] } function:
                return this.Function(function.Name, this.Read(x));
            default:
                throw PrologErrors.DomainError(net.Module + "_expression", this.Context.ResolveDeep(term));
        }
    }

    // A number times the one that is divided by is what is divided, and that one is not zero.
    private Polynomial Divide(Polynomial dividend, Polynomial divisor)
    {
        if (divisor.Constant is { IsZero: false } number)
        {
            return dividend.Times(Fraction.One / number);
        }
        var quotient = Polynomial.OfColumn(net.NewColumn());
        net.Wait(new PolynomialRule(divisor, LinearRelation.NotEqual));
        net.Wait(new PolynomialRule(Polynomial.Add(quotient * divisor, dividend, -1), LinearRelation.Equal));
        return quotient;
    }

    // One of two forms that is known to be no less than either, or no more. The size of a number is the larger one of it and its opposite.
    private Polynomial Limit(string name, bool isAbove, Polynomial x, Polynomial? y)
    {
        var (a, b) = (this.FormOf(x), y is null ? this.FormOf(x.Times(-1)) : this.FormOf(y));
        var result = LinearForm.OfColumn(net.NewColumn());
        foreach (var form in (ReadOnlySpan<LinearForm>)[a, b])
        {
            net.Wait(new PolynomialRule(Polynomial.Of(isAbove ? LinearForm.Add(form, result, -1) : LinearForm.Add(result, form, -1)), LinearRelation.AtMost));
        }
        net.Wait(new FunctionOfFormsRule(name, y is null ? [a] : [a, b], result));
        return Polynomial.Of(result);
    }

    private Polynomial Function(string name, params ReadOnlySpan<Polynomial> arguments)
    {
        var forms = new LinearForm[arguments.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            forms[i] = this.FormOf(arguments[i]);
        }
        var result = LinearForm.OfColumn(net.NewColumn());
        net.Wait(new FunctionOfFormsRule(name, forms, result));
        return Polynomial.Of(result);
    }

    // A form that is worth the same.
    private LinearForm FormOf(Polynomial value)
    {
        if (value.ToLinear() is { } linear)
        {
            return linear;
        }
        var form = LinearForm.OfColumn(net.NewColumn());
        net.Wait(new PolynomialRule(Polynomial.Add(value, Polynomial.Of(form), -1), LinearRelation.Equal));
        return form;
    }
}
