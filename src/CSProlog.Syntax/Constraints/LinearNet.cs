using System.Numerics;

namespace CSProlog;

/// <summary>
/// The constraints that have to do with one another, as they are kept between calls: what the linear ones come to, and those that wait.
/// </summary>
internal sealed class LinearSystem(LinearStore store, WaitingRule[] waiting)
{
    // It must not be changed. A net works on a copy.
    public LinearStore Store => store;

    public WaitingRule[] Waiting => waiting;
}

/// <summary>
/// The variables of <c>library(clpq)</c> or <c>library(clpr)</c> that a call has to do with, and what is known of them.
/// </summary>
/// <remarks>
/// <para>Between calls, variables that have to do with one another share a <see cref="LinearSystem"/>. It is an attribute of a variable that no program sees, the root,
/// as the term <c>'$linear'(System, Variables...)</c> with a variable for each column, and each of those has the root as an attribute. So a change is written in one
/// place, backtracking takes it back, and copying a variable copies the whole.</para>
/// <para>A net brings the systems of the variables that a call mentions together, works on a copy, and writes back what came of it (<see cref="Commit"/>).
/// A variable that can have one value only is bound to it then, and leaves the system.</para>
/// </remarks>
internal sealed class LinearNet(PredicateContext context, string module)
{
    private const string SystemName = "$linear";

    private readonly Dictionary<Var, int> columns = new(ReferenceEqualityComparer.Instance);
    private readonly List<Term> variables = [];
    private readonly List<Var> roots = [];
    private readonly List<WaitingRule> waiting = [];

    // The variables that do not have the root of the system as an attribute.
    private readonly HashSet<Var> fresh = new(ReferenceEqualityComparer.Instance);

    // That a column is what its variable has been bound to since.
    private readonly List<LinearForm> bound = [];

    public PredicateContext Context => context;

    public string Module => module;

    public LinearStore Store { get; private set; } = new(module == ClpqLibrary.Reals, context.CancellationToken);

    public IReadOnlyList<Term> Variables => this.variables;

    public IReadOnlyList<WaitingRule> Waiting => this.waiting;

    // A float as a fraction: the simplest one that is rounded to it, so that 0.1 is a tenth.
    public static Fraction Rounded(double value) => Fraction.Of(Arithmetic.Rationalize(double.IsFinite(value) ? value : throw PrologErrors.EvaluationError("undefined")));

    // The value of a number, or null for any other term.
    public static Fraction? ValueOf(Term term) => term switch
    {
        Integer or Rational => Fraction.Of(Number.Of(term)),
        Float number => Rounded(number.Value),
        _ => null,
    };

    public Term ToTerm(Fraction value) => this.Store.IsReal ? new Float(value.ToNumber().ToDouble()) : value.ToNumber().ToTerm();

    public int NewColumn() => this.ColumnOf(context.NewVariable());

    public int ColumnOf(Var variable)
    {
        if (!this.columns.TryGetValue(variable, out var column))
        {
            if (Attribute.Find(variable.Attributes, module) is { } root)
            {
                this.Load(root);
                return this.columns[variable];
            }
            column = this.Store.AddColumn();
            this.columns.Add(variable, column);
            this.variables.Add(variable);
            this.fresh.Add(variable);
        }
        return column;
    }

    // Brings in the system that a variable is in, whose attribute this is.
    public void Load(Term attribute)
    {
        if (context.Resolve(attribute) is not Var root || Attribute.Find(root.Attributes, module) is not Compound { Name: SystemName, ArgumentSpan: [Opaque { Value: LinearSystem system }, .. var members] })
        {
            throw PrologErrors.TypeError(module, context.ResolveDeep(attribute));
        }
        if (this.roots.Contains(root))
        {
            return;
        }
        this.roots.Add(root);
        var first = this.variables.Count;
        int[] own = [.. Enumerable.Range(first, members.Length)];
        if (first == 0)
        {
            this.Store = new(system.Store, context.CancellationToken);
        }
        else
        {
            this.Store.Append(system.Store);
        }
        this.waiting.AddRange(first == 0 ? system.Waiting : system.Waiting.Select(rule => rule.Renumber(own)));
        var others = new List<Term>();
        for (var i = 0; i < members.Length; i++)
        {
            var member = context.Resolve(members[i]);
            this.variables.Add(member);
            if (member is Var variable)
            {
                // It may have become one that is new here, or one that is in another system.
                if (Attribute.Find(variable.Attributes, module) is not { } its)
                {
                    this.fresh.Add(variable);
                }
                else if (!ReferenceEquals(context.Resolve(its), root))
                {
                    others.Add(its);
                }
                if (!this.columns.TryAdd(variable, first + i))
                {
                    // Two that have become one.
                    this.bound.Add(LinearForm.Add(LinearForm.OfColumn(first + i), LinearForm.OfColumn(this.columns[variable]), -1));
                }
            }
            else
            {
                // It is the binding that is wrong, and not a predicate that this would be the name of.
                var value = ValueOf(member) ?? throw new PrologException(new Compound("error", new Compound("type_error", new Atom(this.Store.IsReal ? "number" : "rational"), context.ResolveDeep(member)), new Var("_")));
                this.bound.Add(LinearForm.OfColumn(first + i).Plus(-value));
            }
        }
        others.ForEach(this.Load);
    }

    public bool Post(LinearForm form, LinearRelation relation) => relation switch
    {
        LinearRelation.Equal => this.Store.AddEquation(form),
        LinearRelation.NotEqual => this.Store.AddDifference(form),
        _ => this.Store.AddBound(form, relation is LinearRelation.Below),
    };

    public bool Post(Polynomial polynomial, LinearRelation relation)
    {
        if (polynomial.ToLinear() is { } linear)
        {
            return this.Post(linear, relation);
        }
        this.Wait(new PolynomialRule(polynomial, relation));
        return true;
    }

    public void Wait(WaitingRule rule) => this.waiting.Add(rule);

    // Follows what is new, until there is nothing new to say of the rules that wait.
    public bool Settle()
    {
        foreach (var form in this.bound)
        {
            if (!this.Store.AddEquation(form))
            {
                return false;
            }
        }
        this.bound.Clear();
        for (var seen = -1; seen != this.Store.Changes;)
        {
            seen = this.Store.Changes;
            WaitingRule[] rules = [.. this.waiting];
            this.waiting.Clear();
            foreach (var rule in rules)
            {
                if (!rule.TryLook(this, out var rest))
                {
                    return false;
                }
                if (rest is not null)
                {
                    this.waiting.Add(rest);
                }
            }
        }
        return true;
    }

    public bool IsPossible(LinearForm zero) => new LinearStore(this.Store, context.CancellationToken).AddEquation(zero);

    // 1 for a form that is never below zero, -1 for one that is never above it, and null for one of which neither is known.
    public int? SignOf(LinearForm form)
        => form.IsConstant ? (form.Constant.Sign < 0 ? -1 : 1)
        : this.Store.Maximize(form.Times(-1)).Value is { Sign: <= 0 } ? 1
        : this.Store.Maximize(form).Value is { Sign: <= 0 } ? -1 : null;

    public Fraction Apply(string function, Fraction[] arguments)
        => ValueOf(Arithmetic.Evaluate(context, new Compound(function, Array.ConvertAll(arguments, this.ToTerm))).ToTerm())!.Value;

    // Writes down what is known now. False when a variable cannot have the value that it has to have, for a reason that is not of this library.
    public bool Commit()
    {
        // Where one variable has two columns, the one that the others are told by is its own.
        for (var i = 0; i < this.variables.Count; i++)
        {
            if (this.variables[i] is Var twice && this.columns[twice] != i && this.Store.IsOpen(i))
            {
                this.columns[twice] = i;
            }
        }
        var kept = new List<int>();
        var bindings = new List<(Var Variable, Term Value)>();
        for (var i = 0; i < this.variables.Count; i++)
        {
            if (this.variables[i] is not Var variable || this.columns[variable] != i)
            {
                continue;
            }
            switch (this.Store.Forms[i])
            {
                case { IsConstant: true, Constant: var value }:
                    bindings.Add((variable, this.ToTerm(value)));
                    break;
                case { Constant.IsZero: true, Terms: [var (other, factor)] } when other != i && factor.IsOne:
                    bindings.Add((variable, this.variables[other]));
                    break;
                default:
                    kept.Add(i);
                    break;
            }
        }
        var root = this.roots.Count > 0 ? this.roots[0] : context.NewVariable();
        foreach (var other in this.roots.Skip(1))
        {
            context.Bindings.SetAttribute(other, module, null);
            context.Unify(other, root);
        }
        if (kept.Count > 0)
        {
            var arguments = new Term[kept.Count + 1];
            var numbers = new int[this.variables.Count];
            for (var i = 0; i < kept.Count; i++)
            {
                arguments[i + 1] = this.variables[kept[i]];
                numbers[kept[i]] = i;
            }
            arguments[0] = new Opaque(new LinearSystem(this.Store.Keep([.. kept]), [.. this.waiting.Select(rule => rule.Renumber(numbers))]));
            context.Bindings.SetAttribute(root, module, Compound.CreateOwned(SystemName, arguments));
        }
        foreach (var column in kept)
        {
            if (this.variables[column] is Var variable && this.fresh.Contains(variable))
            {
                context.Bindings.SetAttribute(variable, module, root);
            }
        }
        foreach (var (variable, value) in bindings)
        {
            // It is all in the system already, so this library need not be asked about it.
            if (!this.fresh.Contains(variable))
            {
                context.Bindings.SetAttribute(variable, module, null);
            }
            if (!context.Unify(variable, value))
            {
                return false;
            }
        }
        return true;
    }
}
