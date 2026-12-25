namespace CSProlog;

/// <summary>
/// The variable bindings of one running query, with a trail to undo them on backtracking.
/// </summary>
/// <remarks>
/// <para>A variable holds its own value, so a value that nothing can reach any more is garbage like everything else, and a program that loops
/// for ever holds no more memory than one that has just begun.</para>
/// <para>The trail records only what backtracking could need: a variable made after the newest choice point is gone when that is gone back to,
/// so binding it needs no entry. <see cref="Protect"/> says how old the newest choice point is.</para>
/// </remarks>
internal sealed class Bindings(PrologEngine engine)
{
    private const long NoChoicePoint = long.MinValue;

    private static readonly object uncertaintyMark = new();

    // The items are a Var that was bound, an AttributeChange, a GlobalSet, or the uncertaintyMark.
    private readonly List<object> trail = [];
    private readonly Stack<(Compound Left, Compound Right)> pending = [];
    private readonly Stack<Term> occursPending = [];
    private readonly Dictionary<string, Term> globals = [];
    private long lastSerial;
    private long lastAdopted = NoChoicePoint;
    private long protectedSerial = NoChoicePoint;

    // Set while something needs every binding on the trail, to undo it without going back to a choice point.
    private bool recordsAll;

    public int Mark => this.trail.Count;

    // The serial number of the newest variable.
    public long LastSerial => this.lastSerial;

    // How often what has been derived so far rests on something that is neither true nor false, such as p with p :- tnot(p).
    public int Uncertainty { get; private set; }

    // Undone on backtracking.
    public void MarkUncertain()
    {
        this.Uncertainty++;
        this.trail.Add(uncertaintyMark);
    }

    // Whether this query has used attributes, so that copying a term has to look for them.
    public bool HasAttributes { get; private set; }

    // The attributed variables that were bound since the machine last looked: their attributes, and what each was bound to.
    public List<(Attribute Attributes, Term Value)> Woken { get; } = [];

    public Var NewVariable() => Var.Create(++this.lastSerial);

    public Var NewVariable(Var original) => Var.CreateFresh(original, ++this.lastSerial);

    // The newest choice point was made when this was the newest variable. Null says that there is no choice point.
    public void Protect(long? serial) => this.protectedSerial = serial ?? NoChoicePoint;

    public static Term Resolve(Term term)
    {
        while (term is Var { Value: { } value })
        {
            term = value;
        }
        return term;
    }

    public Term ResolveDeep(Term term) => TermWalker.Map(term, Resolve, static variable => variable);

    // Like ResolveDeep, but unbound variables become fresh ones, as ISO requires for the ball of throw/1. The variables of "shared" stay as they are.
    // With "attributes", a copy of an attributed variable gets copies of its attributes.
    public Term CopyResolved(Term term, IEnumerable<Var>? shared = null, bool attributes = false)
    {
        var fresh = new Dictionary<Var, Var>(ReferenceEqualityComparer.Instance);
        foreach (var variable in shared ?? [])
        {
            fresh[variable] = variable;
        }
        var attributed = attributes && this.HasAttributes ? new Queue<Var>() : null;
        var copy = TermWalker.Map(term, Resolve, Copy);

        // An attribute can lead to more variables, and back to its own, so the copies are made first and get their attributes one by one.
        while (attributed is not null && attributed.TryDequeue(out var original))
        {
            fresh[original].Attributes = CopyAttributes(original.Attributes);
        }
        return copy;

        Term Copy(Var variable)
        {
            if (!fresh.TryGetValue(variable, out var renamed))
            {
                renamed = this.NewVariable(variable);
                fresh.Add(variable, renamed);
                if (variable.Attributes is not null)
                {
                    attributed?.Enqueue(variable);
                }
            }
            return renamed;
        }

        Attribute? CopyAttributes(Attribute? list) => list is null ? null : new(list.Module, TermWalker.Map(list.Value, Resolve, Copy), CopyAttributes(list.Next));
    }

    // Variables are ordered by age. One whose age is not known comes before all others, in the order in which the query first compares them.
    public long GetVariableOrder(Var variable)
    {
        if (variable.Serial == 0)
        {
            variable.Serial = ++this.lastAdopted;
        }
        return variable.Serial;
    }

    // Tells whether the terms unify, and leaves no bindings behind. "isCertain" is false when an attribute could still object.
    public bool IsUnifiable(Term left, Term right, out bool isCertain)
    {
        var mark = this.Mark;
        this.recordsAll = true;
        var unifiable = this.UnifyRecorded(left, right, engine.OccursCheck);
        this.recordsAll = false;
        isCertain = !unifiable || this.Woken.Count == 0;
        this.UndoTo(mark);
        this.Woken.Clear();
        return unifiable;
    }

    // The bindings that would make the terms equal, as Variable = Value, or null when nothing would.
    public List<Term>? FindUnifier(Term left, Term right)
    {
        var mark = this.Mark;
        this.recordsAll = true;
        var unifiable = this.UnifyRecorded(left, right, occursCheck: false);
        this.recordsAll = false;
        List<Term>? unifier = unifiable ? [.. this.trail.Skip(mark).OfType<Var>().Select(static variable => new Compound("=", variable, variable.Value!))] : null;
        this.UndoTo(mark);
        this.Woken.Clear();
        return unifier;
    }

    public void UndoTo(int mark)
    {
        for (var i = this.trail.Count - 1; i >= mark; i--)
        {
            switch (this.trail[i])
            {
                case Var variable:
                    variable.Value = null;
                    break;
                case AttributeChange change:
                    change.Variable.Attributes = change.Previous;
                    break;
                case GlobalSet set:
                    this.RestoreGlobal(set.Name, set.Previous);
                    break;
                case var other when ReferenceEquals(other, uncertaintyMark):
                    this.Uncertainty--;
                    break;
            }
        }
        this.trail.RemoveRange(mark, this.trail.Count - mark);
    }

    // Drops the entries since the mark that no choice point needs, after a choice point is gone. Each entry is looked at once for each
    // choice point that was made before it and is gone, so a loop with a cut in it does not go over them again and again.
    public void Tidy(int mark)
    {
        if (this.protectedSerial == NoChoicePoint)
        {
            this.trail.Clear();
            return;
        }
        var kept = mark;
        for (var i = mark; i < this.trail.Count; i++)
        {
            var item = this.trail[i];
            if (item switch { Var variable => variable.Serial, AttributeChange change => change.Variable.Serial, _ => NoChoicePoint } <= this.protectedSerial)
            {
                this.trail[kept++] = item;
            }
        }
        this.trail.RemoveRange(kept, this.trail.Count - kept);
    }

    // The global variables that b_setval/2 set in this query. Those of nb_setval/2 belong to the engine.
    public Term? GetGlobal(string name) => this.globals.GetValueOrDefault(name);

    public void SetGlobal(string name, Term? value)
    {
        this.trail.Add(new GlobalSet(name, this.GetGlobal(name)));
        this.RestoreGlobal(name, value);
    }

    private void RestoreGlobal(string name, Term? value)
    {
        if (value is null)
        {
            this.globals.Remove(name);
        }
        else
        {
            this.globals[name] = value;
        }
    }

    // A null value takes the attribute away.
    public void SetAttribute(Var variable, string module, Term? value)
    {
        this.HasAttributes = true;
        if (variable.Serial <= this.protectedSerial)
        {
            this.trail.Add(new AttributeChange(variable, variable.Attributes));
        }
        variable.Attributes = Attribute.With(variable.Attributes, module, value);
    }

    // Leaves no bindings behind when it fails. With the occurs check, a variable is never bound to a term that contains it.
    // Without "occursCheck", the engine setting decides, read on every call so that a change takes effect right away.
    public bool Unify(Term left, Term right, bool? occursCheck = null)
    {
        var mark = this.Mark;
        this.recordsAll = true;
        var unified = this.UnifyRecorded(left, right, occursCheck ?? engine.OccursCheck);
        this.recordsAll = false;
        if (!unified)
        {
            this.UndoTo(mark);
            this.Woken.Clear();
        }
        else if (this.trail.Count > mark)
        {
            this.Tidy(mark);
        }
        return unified;
    }

    // Unifies a goal with the head of a clause. When it fails, the caller goes back to a choice point, or to the mark it has, so it leaves its bindings.
    public bool UnifyHead(Term goal, Term head) => this.UnifyRecorded(goal, head, engine.OccursCheck);

    // Matches a goal with the head of a rule Head => Body, which may bind only the variables of the head, those that are newer than "serial".
    public bool MatchHead(Term goal, Term head, long serial)
    {
        var mark = this.Mark;
        this.recordsAll = true;
        var unified = this.UnifyRecorded(goal, head, occursCheck: false);
        this.recordsAll = false;
        for (var i = mark; unified && i < this.trail.Count; i++)
        {
            unified = this.trail[i] is Var variable && variable.Serial > serial;
        }
        if (!unified)
        {
            this.UndoTo(mark);
            this.Woken.Clear();
        }
        else
        {
            this.Tidy(mark);
        }
        return unified;
    }

    private bool UnifyRecorded(Term left, Term right, bool occursCheck)
    {
        this.pending.Clear();
        if (!this.UnifyOne(left, right, occursCheck))
        {
            return false;
        }
        var pairs = default(TermPairs);
        while (this.pending.TryPop(out var pair))
        {
            if (!pairs.Add(pair.Left, pair.Right))
            {
                continue;
            }
            var argumentsA = pair.Left.ArgumentSpan;
            var argumentsB = pair.Right.ArgumentSpan;
            for (var i = 0; i < argumentsA.Length; i++)
            {
                if (!this.UnifyOne(argumentsA[i], argumentsB[i], occursCheck))
                {
                    return false;
                }
            }
        }
        return true;
    }

    // Compounds that could be equal wait on the stack for their arguments.
    private bool UnifyOne(Term left, Term right, bool occursCheck)
    {
        var a = Resolve(left);
        var b = Resolve(right);
        if (ReferenceEquals(a, b))
        {
            return true;
        }
        if (a is Var variableA)
        {
            // The younger variable is bound to the older one, which others are more likely to know, and a plain one to one that has attributes.
            if (b is Var variableB && (variableA.Attributes is not null ? variableB.Attributes is null : variableB.Attributes is null && variableB.Serial > variableA.Serial))
            {
                this.Bind(variableB, variableA);
                return true;
            }
            if (!occursCheck || !this.Occurs(variableA, b))
            {
                this.Bind(variableA, b);
                return true;
            }
            return false;
        }
        if (b is Var variable)
        {
            if (!occursCheck || !this.Occurs(variable, a))
            {
                this.Bind(variable, a);
                return true;
            }
            return false;
        }
        switch (a, b)
        {
            case (Atom atomA, Atom atomB):
                return atomA.Name == atomB.Name;
            case (Compound compoundA, Compound compoundB):
                if (compoundA.ArgumentSpan.Length != compoundB.ArgumentSpan.Length || compoundA.Name != compoundB.Name)
                {
                    return false;
                }
                this.pending.Push((compoundA, compoundB));
                return true;
            case (Integer integerA, Integer integerB):
                return integerA.Value == integerB.Value;
            case (Rational rationalA, Rational rationalB):
                return rationalA.Equals(rationalB);
            case (Float floatA, Float floatB):
                return floatA.Equals(floatB);
            case (PrologString textA, PrologString textB):
                return textA.Text == textB.Text;
            case (Opaque opaqueA, Opaque opaqueB):
                return opaqueA.Equals(opaqueB);
            default:
                return false;
        }
    }

    // Called for each binding when the occurs check is on, so it reuses one stack.
    private bool Occurs(Var variable, Term term)
    {
        var pending = this.occursPending;
        pending.Clear();
        pending.Push(term);
        while (pending.TryPop(out var current))
        {
            switch (Resolve(current))
            {
                case Var other when ReferenceEquals(other, variable):
                    return true;
                case Compound compound:
                    foreach (var argument in compound.ArgumentSpan)
                    {
                        pending.Push(argument);
                    }
                    break;
            }
        }
        return false;
    }

    private void Bind(Var variable, Term value)
    {
        if (variable.Attributes is { } attributes)
        {
            this.Woken.Add((attributes, value));
        }
        variable.Value = value;
        if (this.recordsAll || variable.Serial <= this.protectedSerial)
        {
            this.trail.Add(variable);
        }
    }

    private sealed record AttributeChange(Var Variable, Attribute? Previous);

    private sealed record GlobalSet(string Name, Term? Previous);
}
