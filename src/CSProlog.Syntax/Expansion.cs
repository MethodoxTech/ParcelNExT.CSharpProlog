namespace CSProlog;

/// <summary>
/// What a program does to its own text while it is read: conditional compilation with <c>:- if(Goal)</c>,
/// and the hooks <c>term_expansion/2</c> and <c>goal_expansion/2</c>, which are predicates of the program.
/// </summary>
internal sealed class Expansion(PrologEngine engine)
{
    // A goal that expands into itself in turns would never end.
    private const int MaxExpansions = 1000;

    // One for each open :- if. "Taken" tells whether one of its parts has been read already, so that :- else is not.
    private readonly Stack<(bool IsReading, bool Taken, bool OuterIsReading)> conditions = [];

    public bool IsReading => !this.conditions.TryPeek(out var condition) || condition.IsReading;

    // True when the directive is one of if/1, elif/1, else/0, and endif/0, which are carried out here.
    public bool TryCondition(Term directive)
    {
        switch (directive)
        {
            case Compound { Name: "if", ArgumentSpan.Length: 1 } test:
                var outer = this.IsReading;
                var holds = outer && this.Holds(test.ArgumentSpan[0]);
                this.conditions.Push((holds, holds, outer));
                return true;
            case Compound { Name: "elif", ArgumentSpan.Length: 1 } test:
                var before = this.PopCondition(directive);
                var isNext = before is { OuterIsReading: true, Taken: false } && this.Holds(test.ArgumentSpan[0]);
                this.conditions.Push((isNext, before.Taken || isNext, before.OuterIsReading));
                return true;
            case Atom { Name: "else" }:
                var last = this.PopCondition(directive);
                this.conditions.Push((last is { OuterIsReading: true, Taken: false }, true, last.OuterIsReading));
                return true;
            case Atom { Name: "endif" }:
                this.PopCondition(directive);
                return true;
            default:
                return false;
        }
    }

    public void End()
    {
        if (this.conditions.Count > 0)
        {
            throw Error("end_of_file_in_conditional_compilation");
        }
    }

    private (bool IsReading, bool Taken, bool OuterIsReading) PopCondition(Term directive)
        => this.conditions.TryPop(out var condition) ? condition : throw Error("no_if_before_" + (directive is Atom atom ? atom.Name : ((Compound)directive).Name));

    private static PrologException Error(string name) => new(new Compound("error", new Compound("syntax_error", new Atom(name)), new Var("_")));

    private bool Holds(Term goal) => engine.Solve(goal).Any();

    // The clauses to add in place of the term, which are the term itself when term_expansion/2 has nothing for it.
    public IEnumerable<Term> ExpandTerm(Term term)
    {
        if (!this.IsDefined("term_expansion"))
        {
            return [term];
        }
        var result = new Var("Expanded");
        if (engine.Solve(new Compound("term_expansion", term, result)).FirstOrDefault() is not { } solution)
        {
            return [term];
        }
        var expanded = new List<Term>();
        var current = solution[result];
        while (current is Compound { IsListCell: true } cell)
        {
            expanded.Add(cell.ArgumentSpan[0]);
            current = cell.ArgumentSpan[1];
        }
        return current is Atom { Name: Atom.EmptyListName } ? expanded : [.. expanded, current];
    }

    // Expands the goals in the body of a clause.
    public Term ExpandClause(Term clause)
    {
        if (!this.IsDefined("goal_expansion") || clause is not Compound { Name: ":-" or "=>", ArgumentSpan.Length: 2 } rule)
        {
            return clause;
        }
        var bindings = new Dictionary<Var, Term>(ReferenceEqualityComparer.Instance);
        var body = this.ExpandGoal(rule.ArgumentSpan[1], bindings);
        return Follow(new Compound(rule.Name, rule.ArgumentSpan[0], body), bindings);
    }

    // Expands a goal that runs by itself, such as a directive.
    public Term ExpandGoal(Term goal)
    {
        if (!this.IsDefined("goal_expansion"))
        {
            return goal;
        }
        var bindings = new Dictionary<Var, Term>(ReferenceEqualityComparer.Instance);
        return Follow(this.ExpandGoal(goal, bindings), bindings);
    }

    private bool IsDefined(string hook) => engine.TryGetPredicate(new(hook, 2), out var entry) && entry is UserPredicate { Clauses.IsEmpty: false };

    // "bindings" are what the hook did to the variables of the clause. The rest of the clause has to follow.
    private Term ExpandGoal(Term goal, Dictionary<Var, Term> bindings)
    {
        for (var i = 0; i < MaxExpansions; i++)
        {
            goal = Follow(goal, bindings);
            if (goal is not (Atom or Compound))
            {
                return goal;
            }
            var result = new Var("Expanded");
            if (engine.Solve(new Compound("goal_expansion", goal, result)).FirstOrDefault() is not { } solution)
            {
                return this.ExpandParts(goal, bindings);
            }
            foreach (var variable in TermWalker.CollectVariables(goal))
            {
                if (solution[variable] is var value && !ReferenceEquals(value, variable))
                {
                    bindings[variable] = value;
                }
            }
            var expanded = solution[result];
            if (expanded.Equals(goal))
            {
                return this.ExpandParts(goal, bindings);
            }
            goal = expanded;
        }
        throw PrologErrors.ResourceError("goal_expansion");
    }

    private Term ExpandParts(Term goal, Dictionary<Var, Term> bindings)
    {
        if (goal is not Compound compound || GoalArguments(new(compound.Name, compound.ArgumentSpan.Length)) is not { Length: > 0 } positions)
        {
            return goal;
        }
        var arguments = compound.ArgumentSpan.ToArray();
        foreach (var position in positions)
        {
            arguments[position] = this.ExpandGoal(arguments[position], bindings);
        }
        return new Compound(compound.Name, arguments);
    }

    // The arguments of a control construct that are goals.
    public static int[] GoalArguments(PredicateIndicator indicator) => (indicator.Name, indicator.Arity) switch
    {
        ("," or ";" or "->" or "*->" or "forall", 2) => [0, 1],
        ("\\+" or "not" or "once" or "ignore" or "call" or "distinct" or "tnot", 1) => [0],
        ("findall" or "bagof" or "setof" or "aggregate_all" or "aggregate", 3) or ("findall", 4) => [1],
        ("aggregate_all" or "aggregate", 4) => [2],
        ("^" or "freeze" or "when" or "limit" or "offset" or "order_by" or "distinct", 2) => [1],
        ("call_nth" or "call_delays", 2) => [0],
        ("catch", 3) => [0, 2],
        ("setup_call_cleanup", 3) => [0, 1, 2],
        ("call_cleanup", 2) => [0, 1],
        _ => [],
    };

    private static Term Follow(Term term, Dictionary<Var, Term> bindings)
        => bindings.Count == 0 ? term : TermWalker.Map(term, value =>
        {
            while (value is Var variable && bindings.TryGetValue(variable, out var next))
            {
                value = next;
            }
            return value;
        }, static variable => variable);
}
