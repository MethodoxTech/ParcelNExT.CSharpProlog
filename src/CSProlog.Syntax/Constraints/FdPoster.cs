using System.Numerics;

namespace CSProlog;

/// <summary>
/// Reads constraints as a program writes them, and puts them to a net as rules.
/// </summary>
internal sealed class FdPoster(FdNet net)
{
    private static readonly BigInteger[] difference = [1, -1];

    // While a constraint is read that is only asked whether it holds: what must be true for its expressions to have a value at all, such as that a divisor is not 0.
    private List<FdCell>? provisos;

    // Two variables that an equation makes the same one. They are unified when the net is done.
    public List<(Term Left, Term Right)> Same { get; } = [];

    public FdNet Net => net;

    private PredicateContext Context => net.Context;

    // Posts a constraint, which can be made of others. False when it is found impossible at once.
    public bool Post(Term constraint)
    {
        var term = this.Context.Resolve(constraint);
        switch (term)
        {
            case Compound { ArgumentSpan: [var left, var right] } compound when IsComparison(compound.Name):
                return this.PostComparison(compound.Name, left, right);
            case Compound { Name: "in", ArgumentSpan: [var x, var domain] }:
                return net.Restrict(this.IntegerCell(x), this.ReadDomain(domain));
            case Compound { Name: "#/\\", ArgumentSpan: [var left, var right] }:
                return this.Post(left) && this.Post(right);
            case Compound { Name: "#\\", ArgumentSpan: [var inner] }:
                return this.PostOpposite(inner);
            case Compound { Name: "#<==>", ArgumentSpan: [var left, var right] }:
                // Of a truth that is known or named, the other side says when it holds.
                return this.Context.Resolve(right) is Var or Integer
                    ? this.Reify(left, this.TruthCell(right)) is not null
                    : this.Reify(right, this.Reify(left)) is not null;
            case Compound { ArgumentSpan.Length: 2 } compound when ConnectiveOf(compound.Name) is not null:
                return this.Reify(compound, FdNet.Constant(1)) is not null;
            default:
                return net.Fix(this.Reify(term), 1);
        }
    }

    public static bool IsComparison(string name) => name is "#=" or "#\\=" or "#<" or "#>" or "#=<" or "#>=";

    // A list, or an error.
    public List<FdCell> CellsOf(Term list)
    {
        var cells = ListShape.RequireProper(this.Context, list).ConvertAll(net.CellOf);
        cells.ForEach(net.Touch);
        return cells;
    }

    public FdCell IntegerCell(Term term)
    {
        var cell = net.CellOf(term);
        net.Touch(cell);
        return cell;
    }

    // Any expression as one variable or number.
    public FdCell CellOfExpression(Term expression) => this.ToCell(this.Read(expression));

    // A sum of variables, counted the given numbers of times, that compares with an expression.
    public bool PostSum(IReadOnlyList<FdCell> cells, IReadOnlyList<BigInteger> factors, string comparison, Term expression)
    {
        var sum = this.Read(expression).Times(-1);
        for (var i = 0; i < cells.Count; i++)
        {
            sum.Add(cells[i], factors[i]);
        }
        this.Add(sum, comparison);
        return true;
    }

    public bool PostComparison(string comparison, Term left, Term right)
    {
        var (a, b) = (this.Context.Resolve(left), this.Context.Resolve(right));
        if (comparison == "#=")
        {
            if (a is Var && b is Var)
            {
                this.IntegerCell(a);
                this.IntegerCell(b);
                this.Same.Add((a, b));
                return true;
            }

            // Z #= X * Y needs no variable in between.
            if (a is Var or Integer && this.TryReadFunction(b, this.IntegerCell(a)))
            {
                return true;
            }
            if (b is Var or Integer && this.TryReadFunction(a, this.IntegerCell(b)))
            {
                return true;
            }
        }
        if (comparison == "#\\=" && (this.PostApart(a, b) || this.PostApart(b, a)))
        {
            return true;
        }
        this.Add(this.Difference(a, b), comparison);
        return true;
    }

    // abs(X - Y) #\= 3 is X - Y #\= 3 and X - Y #\= -3, which asks for no variables in between. Queens that must not meet are written so.
    private bool PostApart(Term left, Term right)
    {
        if (left is not Compound { Name: "abs", ArgumentSpan: [var inner] })
        {
            return false;
        }
        var distance = this.Read(right);
        if (!distance.IsConstant && !(distance is { Constant.Sign: >= 0, Cells: [var only] } && distance.Factors[0].IsOne && only.Domain.Min.Sign >= 0))
        {
            return false;
        }
        foreach (var turned in (ReadOnlySpan<int>)[-1, 1])
        {
            if (!distance.IsConstant || distance.Constant.Sign >= 0)
            {
                var sum = this.Read(inner);
                sum.Add(distance, turned);
                this.Add(sum, "#\\=");
            }
        }
        return true;
    }

    // The truth of a constraint, which is the one given if there is one. Null when it cannot be that one.
    public FdCell? Reify(Term constraint, FdCell? into)
    {
        var term = this.Context.Resolve(constraint);
        switch (term)
        {
            case Var or Integer:
                var own = this.TruthCell(term);
                if (into is not null)
                {
                    net.Add(new LinearRule(difference, FdRelation.Equal, 0), own, into);
                }
                return into ?? own;
            case Compound { ArgumentSpan: [var left, var right] } compound when IsComparison(compound.Name):
                var outer = this.provisos;
                this.provisos = [];
                var sum = this.Difference(left, right);
                var provisos = this.provisos;
                this.provisos = outer;
                into ??= net.NewCell(IntegerSet.Truths);
                var rule = RuleOf(sum, compound.Name);

                // It holds when it compares so and everything in it has a value.
                var truth = provisos.Count == 0 ? into : net.NewCell(IntegerSet.Truths);
                net.Add(new TruthOfSumRule(rule), [truth, .. sum.Cells]);
                for (var i = 0; i < provisos.Count; i++)
                {
                    var both = i == provisos.Count - 1 ? into : net.NewCell(IntegerSet.Truths);
                    net.Add(new ConnectiveRule(FdConnective.And), truth, provisos[i], both);
                    truth = both;
                }
                return into;
            case Compound { Name: "in", ArgumentSpan: [var x, var domain] }:
                into ??= net.NewCell(IntegerSet.Truths);
                net.Add(new TruthOfMemberRule(this.ReadDomain(domain)), into, this.IntegerCell(x));
                return into;
            case Compound { Name: "#\\", ArgumentSpan: [var inner] }:
                var opposite = this.Reify(inner);
                into ??= net.NewCell(IntegerSet.Truths);
                net.Add(new LinearRule([1, 1], FdRelation.Equal, 1), opposite, into);
                return into;
            case Compound { ArgumentSpan: [var left, var right] } compound when ConnectiveOf(compound.Name) is { } connective:
                var (first, second) = compound.Name == "#<==" ? (this.Reify(right), this.Reify(left)) : (this.Reify(left), this.Reify(right));
                into ??= net.NewCell(IntegerSet.Truths);
                net.Add(new ConnectiveRule(connective), first, second, into);
                return into;
            default:
                throw PrologErrors.DomainError("clpfd_reifiable_expression", this.Context.ResolveDeep(term));
        }
    }

    public FdCell Reify(Term constraint) => this.Reify(constraint, null)!;

    // Low..High, a number, or several of them joined by \/.
    public IntegerSet ReadDomain(Term domain)
    {
        switch (this.Context.Resolve(domain))
        {
            case Integer integer:
                return IntegerSet.Of(integer.Value);
            case Compound { Name: "..", ArgumentSpan: [var low, var high] }:
                return IntegerSet.Of(this.ReadEnd(low), this.ReadEnd(high));
            case Compound { Name: "\\/", ArgumentSpan: [var left, var right] }:
                return this.ReadDomain(left).Union(this.ReadDomain(right));
            case Var:
                throw PrologErrors.InstantiationError();
            default:
                throw PrologErrors.TypeError("clpfd_domain", this.Context.ResolveDeep(domain));
        }
    }

    private Edge ReadEnd(Term end) => this.Context.Resolve(end) switch
    {
        Integer integer => integer.Value,
        Atom { Name: "inf" } => Edge.Inf,
        Atom { Name: "sup" } => Edge.Sup,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw PrologErrors.TypeError("clpfd_domain", this.Context.ResolveDeep(other)),
    };

    private static FdConnective? ConnectiveOf(string name) => name switch
    {
        "#/\\" => FdConnective.And,
        "#\\/" => FdConnective.Or,
        "#\\" => FdConnective.ExclusiveOr,
        "#==>" or "#<==" => FdConnective.Implies,
        "#<==>" => FdConnective.Same,
        _ => null,
    };

    private bool PostOpposite(Term constraint)
    {
        switch (this.Context.Resolve(constraint))
        {
            case Compound { Name: "in", ArgumentSpan: [var x, var domain] }:
                return net.Restrict(this.IntegerCell(x), this.ReadDomain(domain).Complement());
            case Compound { Name: "#\\", ArgumentSpan: [var inner] }:
                return this.Post(inner);
            default:
                return this.Reify(constraint, FdNet.Constant(0)) is not null;
        }
    }

    private FdCell TruthCell(Term term)
    {
        if (this.Context.Resolve(term) is Integer { Value: var value } integer && !value.IsZero && !value.IsOne)
        {
            throw PrologErrors.TypeError("boolean", integer);
        }
        var cell = this.IntegerCell(term);
        if (cell.Variable is not null && !net.Restrict(cell, IntegerSet.Truths))
        {
            // It is a truth and cannot be one, which nothing makes good.
            net.Add(new LinearRule([], FdRelation.Equal, 1));
        }
        return cell;
    }

    private void Add(FdSum sum, string comparison) => net.Add(RuleOf(sum, comparison), [.. sum.Cells]);

    private FdSum Difference(Term left, Term right)
    {
        var sum = this.Read(left);
        sum.Add(this.Read(right), -1);
        return sum;
    }

    // Sum Comparison 0, as a rule about the variables in it. A greater one is a smaller one turned round.
    private static LinearRule RuleOf(FdSum sum, string comparison)
    {
        var isTurned = comparison is "#>" or "#>=";
        BigInteger[] factors = [.. sum.Factors.Select(factor => isTurned ? -factor : factor)];
        var limit = isTurned ? sum.Constant : -sum.Constant;
        return comparison switch
        {
            "#=" => new(factors, FdRelation.Equal, limit),
            "#\\=" => new(factors, FdRelation.NotEqual, limit),
            "#<" or "#>" => new(factors, FdRelation.AtMost, limit - 1, isTurned),
            _ => new(factors, FdRelation.AtMost, limit, isTurned),
        };
    }

    private FdSum Read(Term expression)
    {
        var term = this.Context.Resolve(expression);
        if (term is Compound && !DeepRecursion.HasRoom())
        {
            return DeepRecursion.Continue((this, term), static state => state.Item1.Read(state.term));
        }
        switch (term)
        {
            case Integer integer:
                return new FdSum(integer.Value);
            case Var:
                return new FdSum(this.IntegerCell(term));
            case Compound { Name: "?" or "#", ArgumentSpan: [var inner] }:
                return new FdSum(this.IntegerCell(inner));
            case Compound { Name: "+", ArgumentSpan: [var x] }:
                return this.Read(x);
            case Compound { Name: "-", ArgumentSpan: [var x] }:
                return this.Read(x).Times(-1);
            case Compound { Name: "\\", ArgumentSpan: [var x] }:
                // Every bit turned round is one less than the number turned round.
                return this.Read(x).Times(-1).Plus(-1);
            case Compound { Name: "+" or "-", ArgumentSpan: [var x, var y] } compound:
                var sum = this.Read(x);
                sum.Add(this.Read(y), compound.Name == "+" ? 1 : -1);
                return sum;
            case Compound { Name: "*", ArgumentSpan: [var x, var y] }:
                var (left, right) = (this.Read(x), this.Read(y));
                return left.IsConstant ? right.Times(left.Constant) : right.IsConstant ? left.Times(right.Constant) : new FdSum(this.Apply(FdFunction.Times, this.ToCell(left), this.ToCell(right), null));
            default:
                var value = net.NewCell();
                return this.TryReadFunction(term, value) ? new FdSum(value) : throw PrologErrors.DomainError("clpfd_expression", this.Context.ResolveDeep(term));
        }
    }

    // An expression that is a function and not a sum, whose value is the variable given.
    private bool TryReadFunction(Term term, FdCell value)
    {
        if (term is not Compound { ArgumentSpan.Length: 1 or 2 } compound || FunctionOf(compound.Name, compound.ArgumentSpan.Length) is not { } function)
        {
            return false;
        }
        var x = this.Read(compound.ArgumentSpan[0]);
        if (compound.ArgumentSpan.Length == 1)
        {
            this.Apply(function, this.ToCell(x), null, value);
            return true;
        }
        var y = this.Read(compound.ArgumentSpan[1]);
        if (function is FdFunction.Times && (x.IsConstant || y.IsConstant))
        {
            var sum = x.IsConstant ? y.Times(x.Constant) : x.Times(y.Constant);
            sum.Add(value, -1);
            this.Add(sum, "#=");
            return true;
        }
        this.Apply(function, this.ToCell(x), this.ToCell(y), value);
        return true;
    }

    private static FdFunction? FunctionOf(string name, int arity) => (name, arity) switch
    {
        ("*", 2) => FdFunction.Times,
        ("//", 2) => FdFunction.Quotient,
        ("div", 2) => FdFunction.FloorQuotient,
        ("rem", 2) => FdFunction.Remainder,
        ("mod", 2) => FdFunction.Modulo,
        ("^", 2) => FdFunction.Power,
        ("max", 2) => FdFunction.Largest,
        ("min", 2) => FdFunction.Smallest,
        ("/\\", 2) => FdFunction.And,
        ("\\/", 2) => FdFunction.Or,
        ("xor", 2) => FdFunction.ExclusiveOr,
        ("<<", 2) => FdFunction.ShiftLeft,
        (">>", 2) => FdFunction.ShiftRight,
        ("abs", 1) => FdFunction.Absolute,
        ("msb", 1) => FdFunction.HighestBit,
        ("lsb", 1) => FdFunction.LowestBit,
        ("popcount", 1) => FdFunction.BitCount,
        _ => null,
    };

    private FdCell Apply(FdFunction function, FdCell x, FdCell? y, FdCell? value)
    {
        value ??= net.NewCell();
        if (y is null)
        {
            if (function is not FdFunction.Absolute)
            {
                // Which bits are set is asked only of numbers that are not below 0, and which is the highest or lowest only when there is one.
                x = this.Provide(x, function is FdFunction.BitCount ? FdFunction.NotNegative : FdFunction.Positive);
            }
            net.Add(new FunctionRule(function), x, value);
            return value;
        }
        y = function switch
        {
            FdFunction.Quotient or FdFunction.FloorQuotient or FdFunction.Remainder or FdFunction.Modulo => this.Provide(y, FdFunction.NotZero),
            FdFunction.Power when this.provisos is not null => this.Provide(y, FdFunction.NotNegative),
            _ => y,
        };
        net.Add(new FunctionRule(function), x, y, value);
        return value;
    }

    // An argument that the function takes. A constraint that has to hold rules out what it does not take. One that is only asked about is false for that, and goes on with something else in its place.
    private FdCell Provide(FdCell argument, FdFunction with)
    {
        var allowed = with switch
        {
            FdFunction.NotZero => IntegerSet.All.Without(0),
            FdFunction.Positive => IntegerSet.Of(1, Edge.Sup),
            _ => IntegerSet.Of(0, Edge.Sup),
        };
        if (argument.Domain.Intersect(allowed).Equals(argument.Domain))
        {
            return argument;
        }
        if (this.provisos is null)
        {
            if (!net.Restrict(argument, allowed))
            {
                net.Add(new LinearRule([], FdRelation.Equal, 1));
            }
            return argument;
        }
        var (truth, other) = (net.NewCell(IntegerSet.Truths), net.NewCell());
        net.Add(new TruthOfMemberRule(allowed), truth, argument);
        net.Add(new FunctionRule(with), argument, other);
        this.provisos.Add(truth);
        return other;
    }

    private FdCell ToCell(FdSum sum)
    {
        if (sum.IsConstant)
        {
            return FdNet.Constant(sum.Constant);
        }
        if (sum.Constant.IsZero && sum.Cells is [var only] && sum.Factors[0].IsOne)
        {
            return only;
        }
        var value = net.NewCell();
        sum.Add(value, -1);
        this.Add(sum, "#=");
        return value;
    }

    /// <summary>
    /// Variables counted some number of times each, and a number.
    /// </summary>
    private sealed class FdSum(BigInteger constant)
    {
        public FdSum(FdCell cell)
            : this(cell.Variable is null ? cell.Value : BigInteger.Zero)
        {
            if (cell.Variable is not null)
            {
                this.Cells.Add(cell);
                this.Factors.Add(1);
            }
        }

        public List<FdCell> Cells { get; } = [];

        public List<BigInteger> Factors { get; } = [];

        public BigInteger Constant { get; private set; } = constant;

        public bool IsConstant => this.Cells.Count == 0;

        public FdSum Plus(BigInteger number)
        {
            this.Constant += number;
            return this;
        }

        public FdSum Times(BigInteger number)
        {
            this.Constant *= number;
            for (var i = this.Factors.Count - 1; i >= 0; i--)
            {
                this.Factors[i] *= number;
                if (this.Factors[i].IsZero)
                {
                    this.Factors.RemoveAt(i);
                    this.Cells.RemoveAt(i);
                }
            }
            return this;
        }

        public void Add(FdSum other, BigInteger times)
        {
            this.Constant += other.Constant * times;
            for (var i = 0; i < other.Cells.Count; i++)
            {
                this.Add(other.Cells[i], other.Factors[i] * times);
            }
        }

        public void Add(FdCell cell, BigInteger factor)
        {
            if (cell.Variable is null)
            {
                this.Constant += cell.Value * factor;
            }
            else if (!factor.IsZero)
            {
                // Those that are the same are put together by the rule.
                this.Cells.Add(cell);
                this.Factors.Add(factor);
            }
        }
    }
}
