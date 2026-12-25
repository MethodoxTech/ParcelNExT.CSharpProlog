namespace CSProlog;

/// <summary>
/// Runs one query. It keeps goals and choice points in its own data, not on the C# call stack,
/// so it can stop after each step and go on later.
/// </summary>
internal sealed partial class Machine : IDisposable
{
    public const int MaxCallArity = 8;

    private const int StepsBetweenClockChecks = 16;

    private static readonly IReadOnlyList<Term> noArguments = [];
    private static readonly TimeSpan cleanupLimit = TimeSpan.FromSeconds(2);
    private static readonly Atom failAtom = new("fail");
    private static readonly Atom trueAtom = new("true");

    private readonly PrologEngine engine;
    private readonly Bindings bindings;
    private readonly ChoicePointStack choicePoints;
    private readonly Dictionary<Var, Var> ownVariables = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Var, Var> givenVariables = new(ReferenceEqualityComparer.Instance);
    private readonly PredicateContext context;
    private readonly CancellationToken cancellationToken;
    private Goal? goals;
    private bool needBacktrack;
    private int currentDepth = 1;

    // A tracer report that did not finish at once. The machine waits for it, then applies its action and runs Resume.
    private PendingReport? pendingReport;

    // The traced call whose inside is skipped by TraceAction.Skip, until it exits or fails.
    private TraceBox? skipping;

    // The predicate that is running now, to say where an error came from.
    private PredicateIndicator running;

    // The goals that follow the work that may throw now. A catch is active while its exit marker is in them.
    private Goal? faultContinuation;

    public Machine(PrologEngine engine, Term query, CancellationToken cancellationToken)
    {
        this.engine = engine;
        this.bindings = new Bindings(engine);
        this.choicePoints = new ChoicePointStack(this.bindings);
        this.cancellationToken = cancellationToken;
        this.context = new PredicateContext(engine, this.bindings, cancellationToken);

        // A variable holds its own value, so the query runs on a copy with variables of its own. What it is given can be in use elsewhere.
        this.goals = new CallGoal(TermWalker.Map(query, static term => term, variable =>
        {
            if (!this.ownVariables.TryGetValue(variable, out var own))
            {
                own = this.bindings.NewVariable(variable);
                this.ownVariables.Add(variable, own);
                this.givenVariables.Add(own, variable);
            }
            return own;
        }), 0, null);
    }

    // The values of the variables of the query. An answer may be a cyclic term, which then ends in the variable it goes back to.
    public Dictionary<Var, Term> ResolveAnswer(IReadOnlyList<Var> variables)
    {
        // Of several variables that are the same one and have no value, the last stands for all of them, so that X = Y reads X = Y.
        this.givenVariables.Clear();
        foreach (var variable in variables)
        {
            var own = this.ownVariables[variable];
            this.givenVariables[own] = variable;
            if (Bindings.Resolve(own) is Var same)
            {
                this.givenVariables[same] = variable;
            }
        }
        return variables.ToDictionary(variable => variable, variable => this.ToAnswer(this.ownVariables[variable]));
    }

    // What the attributes of the unbound variables in the answer ask for, such as dif(X, a), in terms of the query.
    // An answer that is neither true nor false says so with the goal that is the same, undefined.
    public List<Term> ResolveResidue(IEnumerable<Var> variables)
    {
        List<Term> residue = this.bindings.HasAttributes ? [.. AttributeBuiltins.Residue(this.context, variables.Select(variable => (Term)this.ownVariables[variable]), isAnswer: true).Select(this.ToAnswer)] : [];
        if (this.bindings.Uncertainty > 0)
        {
            residue.Add(new Atom("undefined"));
        }
        return residue;
    }

    private Term ToAnswer(Term term) => TermWalker.MapWithCycles(term, Bindings.Resolve, variable => this.givenVariables.GetValueOrDefault(variable, variable));

    // Runs until a solution, the end, or the deadline (a Stopwatch timestamp). At the deadline it pauses, and the next call goes on.
    public MachineStatus Next(long? deadline)
    {
        var status = this.Run(deadline);
        if (status == MachineStatus.Solution)
        {
            this.needBacktrack = true;
        }
        return status;
    }

    // The tracer task that the machine waits for, when Next returned WaitingForTracer.
    public Task? PendingTracerTask => this.pendingReport?.Task;

    public void Dispose() => this.CutQuietly(0);

    private MachineStatus Run(long? deadline)
    {
        for (var steps = 1; ; steps++)
        {
            this.cancellationToken.ThrowIfCancellationRequested();
            // Check in every kind of iteration. A loop that alternates two kinds can keep one kind off every checked step.
            if (deadline is not null && (steps % StepsBetweenClockChecks) == 0 && System.Diagnostics.Stopwatch.GetTimestamp() >= deadline)
            {
                return MachineStatus.Paused;
            }
            try
            {
                if (this.pendingReport is { } pending)
                {
                    if (!pending.Task.IsCompleted)
                    {
                        return MachineStatus.WaitingForTracer;
                    }
                    this.pendingReport = null;
                    this.ApplyTraceAction(pending.Box, pending.Port, pending.Task.GetAwaiter().GetResult());
                    pending.Resume();
                    continue;
                }
                if (this.needBacktrack)
                {
                    this.needBacktrack = false;
                    this.bindings.Woken.Clear();
                    if (!this.Backtrack())
                    {
                        return MachineStatus.NoMoreSolutions;
                    }
                    this.Wake();
                    continue;
                }
                if (this.goals is null)
                {
                    return MachineStatus.Solution;
                }
                var goal = this.goals;
                this.goals = goal.Next;
                if (this.Step(goal))
                {
                    this.Wake();
                }
                else
                {
                    this.needBacktrack = true;
                }
            }
            catch (PrologException exception)
            {
                exception.AddContext(this.running.WithoutLibraryPrefix());
                // Not an exception filter, because TryCatch changes the machine and disposes iterators.
                var settled = this.ToAnswer(exception.ErrorTerm);
                if (!this.TryCatch(exception))
                {
                    exception.Settle(settled);
                    throw;
                }
                this.needBacktrack = false;
                this.Wake();
            }
        }
    }

    // Asks the attributes of the variables that the last step bound, before anything else runs. When one objects, the binding fails.
    private void Wake()
    {
        var woken = this.bindings.Woken;
        if (woken.Count == 0)
        {
            return;
        }
        for (var i = woken.Count - 1; i >= 0; i--)
        {
            var (attributes, value) = woken[i];
            Term? hooks = null;
            for (var attribute = attributes; attribute is not null; attribute = attribute.Next)
            {
                var hook = AttributeBuiltins.HookOf(this.engine, attribute.Module, attribute.Value, value);
                hooks = hooks is null ? hook : new Compound(",", hooks, hook);
            }
            this.goals = this.NewCallGoal(hooks!, this.choicePoints.Count, this.goals);
        }
        woken.Clear();
    }

    private bool Step(Goal goal)
    {
        this.faultContinuation = goal.Next;
        return goal switch
        {
            CallGoal call => this.StepCall(call),
            CutGoal cut => this.StepCut(cut),
            SoftCutGoal cut => StepSoftCut(cut),
            CatchExitGoal exit => this.StepCatchExit(exit),
            CleanupExitGoal exit => this.StepCleanupExit(exit),
            FindallCollectGoal collect => this.StepFindallCollect(collect),
            TraceExitGoal exit => this.StepTraceExit(exit),
            NegationExitGoal exit => this.StepNegationExit(exit),
            TableAnswerGoal answer => this.StepTableAnswer(answer),
            TableMergeGoal merge => this.StepTableMerge(merge),
        };
    }

    private bool StepTraceExit(TraceExitGoal exit)
    {
        this.Report(TracePort.Exit, exit.Box, static () => { });
        return true;
    }

    // Reports a port to the tracer, then runs "resume". If the tracer doesn't answer at once,
    // the machine stops with WaitingForTracer, and runs "resume" after the answer comes.
    private void Report(TracePort port, TraceBox box, Action resume)
    {
        var tracer = this.engine.Tracer;
        var reported = tracer is not null
            && this.engine.IsTraced(box.Indicator)
            && (this.skipping is null || ReferenceEquals(box, this.skipping) || box.Depth <= this.skipping.Depth);
        if (!reported)
        {
            resume();
            return;
        }
        var answer = tracer!(new TraceEvent(port, this.Snapshot(box.Goal), box.Depth));
        if (answer.IsCompletedSuccessfully)
        {
            this.ApplyTraceAction(box, port, answer.Result);
            resume();
            return;
        }
        this.pendingReport = new PendingReport(answer.AsTask(), box, port, resume);
    }

    private void ApplyTraceAction(TraceBox box, TracePort port, TraceAction action)
    {
        if (ReferenceEquals(box, this.skipping) && port is TracePort.Exit or TracePort.Fail)
        {
            this.skipping = null;
        }
        switch (action)
        {
            case TraceAction.Skip when port is TracePort.Call or TracePort.Redo:
                this.skipping = box;
                break;
            case TraceAction.Leap:
                this.engine.TraceMode = false;
                break;
            case TraceAction.Abort:
                throw new OperationCanceledException("The tracer aborted the query.");
        }
    }

    // The goal with its current bindings. A cyclic term is shown without following its bindings.
    private Term Snapshot(Term goal)
    {
        try
        {
            return this.bindings.ResolveDeep(goal);
        }
        catch (PrologException)
        {
            return Bindings.Resolve(goal);
        }
    }

    private CallGoal NewCallGoal(Term term, int cutBarrier, Goal? next) => new(term, cutBarrier, next, this.currentDepth);

    private bool StepCut(CutGoal cut)
    {
        this.CutTo(cut.Height);
        return true;
    }

    // The condition of *-> has an answer, so the else branch is not tried any more, while the condition can still be asked for more.
    private static bool StepSoftCut(SoftCutGoal cut)
    {
        cut.Else.IsCut = true;
        return true;
    }

    private bool StepCatchExit(CatchExitGoal exit)
    {
        // When the goal of catch/3 left no choice points, the catch choice point is not needed any more.
        if (this.choicePoints.Count > 0 && ReferenceEquals(this.choicePoints.Top, exit.ChoicePoint))
        {
            this.choicePoints.Pop();
        }
        return true;
    }

    private bool StepCleanupExit(CleanupExitGoal exit)
    {
        if (this.choicePoints.Count > 0 && ReferenceEquals(this.choicePoints.Top, exit.ChoicePoint))
        {
            this.choicePoints.Pop();
            this.goals = this.CleanupGoal(exit.ChoicePoint, this.goals);
        }
        return true;
    }

    // Whether the cleanup succeeds makes no difference, and it is not gone back into.
    private CallGoal CleanupGoal(CleanupChoicePoint choicePoint, Goal? next) => new(new Compound("ignore", choicePoint.Cleanup), this.choicePoints.Count, next, choicePoint.Depth);

    private bool StepCall(CallGoal goal)
    {
        this.currentDepth = goal.Depth;
        var term = Bindings.Resolve(goal.Term);
        this.running = term is Atom or Compound ? PredicateIndicator.Of(term) : new("call", 1);

        // A goal given as a variable acts like call/1, so a cut inside it stays inside it.
        var cutBarrier = goal.Term is Var ? this.choicePoints.Count : goal.CutBarrier;
        switch (term)
        {
            case Var:
                throw PrologErrors.InstantiationError();
            case Atom { Name: "!" }:
                this.CutTo(cutBarrier);
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == ",":
                this.goals = this.NewCallGoal(compound.ArgumentSpan[0], cutBarrier, this.NewCallGoal(compound.ArgumentSpan[1], cutBarrier, this.goals));
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == ";":
                this.StepDisjunction(compound.ArgumentSpan[0], compound.ArgumentSpan[1], cutBarrier);
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == "->":
                this.StepIfThenElse(compound.ArgumentSpan[0], compound.ArgumentSpan[1], null, cutBarrier);
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == "*->":
                this.goals = this.NewCallGoal(compound.ArgumentSpan[0], this.choicePoints.Count, this.NewCallGoal(compound.ArgumentSpan[1], cutBarrier, this.goals));
                return true;
            case Compound { ArgumentSpan.Length: 1 } compound when compound.Name is "\\+" or "not":
                this.StepNegation(compound.ArgumentSpan[0]);
                return true;
            case Compound { ArgumentSpan.Length: 1 } compound when compound.Name == "once":
                this.StepIfThenElse(compound.ArgumentSpan[0], trueAtom, null, this.choicePoints.Count);
                return true;
            case Compound { ArgumentSpan.Length: 1 } compound when compound.Name == "ignore":
                this.StepIfThenElse(compound.ArgumentSpan[0], trueAtom, trueAtom, this.choicePoints.Count);
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == "forall":
                // Runs as \+ (Condition, \+ Action).
                this.StepNegation(new Compound(",", compound.ArgumentSpan[0], new Compound("\\+", compound.ArgumentSpan[1])));
                return true;
            case Compound { ArgumentSpan.Length: 3 } compound when compound.Name == "findall":
                this.StepFindall(compound.ArgumentSpan[0], compound.ArgumentSpan[1], compound.ArgumentSpan[2]);
                return true;
            case Compound { ArgumentSpan.Length: 3 } compound when compound.Name is "bagof" or "setof":
                this.StepBagof(compound.ArgumentSpan[0], compound.ArgumentSpan[1], compound.ArgumentSpan[2], compound.Name);
                return true;
            case Compound { ArgumentSpan.Length: 3 } compound when compound.Name == "setup_call_cleanup":
                this.StepIfThenElse(compound.ArgumentSpan[0], new Compound("call_cleanup", compound.ArgumentSpan[1], compound.ArgumentSpan[2]), null, this.choicePoints.Count);
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == "call_cleanup":
                this.StepCallCleanup(compound.ArgumentSpan[0], compound.ArgumentSpan[1]);
                return true;
            case Compound { ArgumentSpan.Length: 2 } compound when compound.Name == ":":
                this.goals = this.NewCallGoal(this.InModule(Bindings.Resolve(compound.ArgumentSpan[0]), compound.ArgumentSpan[1]), cutBarrier, this.goals);
                return true;
            case Compound { ArgumentSpan.Length: 3 } compound when compound.Name == "catch":
                this.StepCatch(compound.ArgumentSpan[0], compound.ArgumentSpan[1], compound.ArgumentSpan[2]);
                return true;
            case Compound { ArgumentSpan.Length: >= 1 and <= MaxCallArity } compound when compound.Name == "call":
                this.goals = this.NewCallGoal(this.BuildCallGoal(compound), this.choicePoints.Count, this.goals);
                return true;
            case Atom or Compound:
                return this.Call(term, goal.Depth);
            default:
                throw PrologErrors.TypeError("callable", term);
        }
    }

    private void StepDisjunction(Term left, Term right, int cutBarrier)
    {
        if (left is Compound { Name: "->", ArgumentSpan.Length: 2 } ifThen)
        {
            this.StepIfThenElse(ifThen.ArgumentSpan[0], ifThen.ArgumentSpan[1], right, cutBarrier);
            return;
        }
        if (left is Compound { Name: "*->", ArgumentSpan.Length: 2 } softCut)
        {
            var otherwise = new AlternativeChoicePoint(this.bindings.Mark, this.NewCallGoal(right, cutBarrier, this.goals));
            this.choicePoints.Push(otherwise);
            this.goals = this.NewCallGoal(softCut.ArgumentSpan[0], this.choicePoints.Count, new SoftCutGoal(otherwise, this.NewCallGoal(softCut.ArgumentSpan[1], cutBarrier, this.goals)));
            return;
        }
        this.choicePoints.Push(new AlternativeChoicePoint(this.bindings.Mark, this.NewCallGoal(right, cutBarrier, this.goals)));
        this.goals = this.NewCallGoal(left, cutBarrier, this.goals);
    }

    // The condition is opaque to cut. The then and else branches are transparent to cut.
    private void StepIfThenElse(Term condition, Term then, Term? @else, int cutBarrier)
    {
        var height = this.choicePoints.Count;
        if (@else is not null)
        {
            this.choicePoints.Push(new AlternativeChoicePoint(this.bindings.Mark, this.NewCallGoal(@else, cutBarrier, this.goals)));
        }
        this.goals = this.NewCallGoal(condition, this.choicePoints.Count, new CutGoal(height, this.NewCallGoal(then, cutBarrier, this.goals)));
    }

    // Runs as (Goal -> fail ; true), but an answer that is neither true nor false does not decide it.
    private void StepNegation(Term goal)
    {
        var height = this.choicePoints.Count;
        var choicePoint = new NegationChoicePoint(this.bindings.Mark, this.goals, this.bindings.Uncertainty);
        this.choicePoints.Push(choicePoint);
        this.goals = this.NewCallGoal(goal, this.choicePoints.Count, new NegationExitGoal(choicePoint, height, this.goals));
    }

    private bool StepNegationExit(NegationExitGoal exit)
    {
        if (this.bindings.Uncertainty > exit.ChoicePoint.Uncertainty)
        {
            exit.ChoicePoint.IsUncertain = true;
            return false;
        }
        this.goals = this.NewCallGoal(failAtom, exit.Height, this.goals);
        this.CutTo(exit.Height);
        return true;
    }

    private bool ResumeNegation(NegationChoicePoint choicePoint)
    {
        this.choicePoints.Pop();
        if (choicePoint.IsUncertain)
        {
            this.bindings.MarkUncertain();
        }
        this.goals = choicePoint.Continuation;
        return true;
    }

    private void StepFindall(Term template, Term goal, Term bag)
    {
        ListShape.RequireListOrPartialList(this.context, bag);
        var choicePoint = new FindallChoicePoint(this.bindings.Mark, this.goals, template, bag, this.bindings.Uncertainty);
        this.choicePoints.Push(choicePoint);
        this.goals = this.NewCallGoal(goal, this.choicePoints.Count, new FindallCollectGoal(choicePoint, this.goals));
    }

    private bool StepFindallCollect(FindallCollectGoal collect)
    {
        collect.ChoicePoint.Results.Add(this.bindings.CopyResolved(collect.ChoicePoint.Template, attributes: true));
        collect.ChoicePoint.IsUncertain |= this.bindings.Uncertainty > collect.ChoicePoint.Uncertainty;
        return false;
    }

    // Runs as findall(Witness-Template, Goal, Pairs), then groups the pairs by the witness (the free variables of Goal).
    private void StepBagof(Term template, Term goal, Term bag, string kind)
    {
        ListShape.RequireListOrPartialList(this.context, bag);
        var existential = new HashSet<Var>(ReferenceEqualityComparer.Instance);
        var inner = Bindings.Resolve(goal);
        while (inner is Compound { Name: "^", ArgumentSpan.Length: 2 } quantified)
        {
            existential.UnionWith(TermWalker.CollectVariables(this.bindings.ResolveDeep(quantified.ArgumentSpan[0])));
            inner = Bindings.Resolve(quantified.ArgumentSpan[1]);
        }
        existential.UnionWith(TermWalker.CollectVariables(this.bindings.ResolveDeep(template)));
        var free = TermWalker.CollectVariables(this.bindings.ResolveDeep(inner)).Where(variable => !existential.Contains(variable)).ToArray();
        Term witness = free.Length == 0 ? new Atom("$w") : new Compound("$w", free);
        var pairs = this.bindings.NewVariable();
        var query = new Compound(",",
            new Compound("findall", new Compound("-", witness, template), inner, pairs),
            new Compound(AllSolutions.GroupsPredicateName, witness, pairs, bag, new Atom(kind)));
        this.goals = this.NewCallGoal(query, this.choicePoints.Count, this.goals);
    }

    private void StepCallCleanup(Term goal, Term cleanup)
    {
        var choicePoint = new CleanupChoicePoint(this.bindings.Mark, this.goals, cleanup, this.currentDepth);
        this.choicePoints.Push(choicePoint);
        this.goals = this.NewCallGoal(goal, this.choicePoints.Count, new CleanupExitGoal(choicePoint, this.goals));
    }

    // All predicates share one space of names, so Module:Goal is the goal, unless it is a hook that the module has for itself.
    private Term InModule(Term module, Term goal)
    {
        if (module is not Atom { Name: var name })
        {
            throw module is Var ? PrologErrors.InstantiationError() : PrologErrors.TypeError("module", module);
        }
        var resolved = Bindings.Resolve(goal);
        return resolved is Compound compound && this.engine.TryGetPredicate(PredicateIndicator.Of(resolved).InModule(name), out _)
            ? compound.Rename(PredicateIndicator.ModuleName(name, compound.Name))
            : resolved;
    }

    private void StepCatch(Term goal, Term catcher, Term recovery)
    {
        var choicePoint = new CatchChoicePoint(this.bindings.Mark, this.goals, catcher, recovery, this.currentDepth);
        this.choicePoints.Push(choicePoint);
        this.goals = this.NewCallGoal(goal, this.choicePoints.Count, new CatchExitGoal(choicePoint, this.goals));
    }

    private Term BuildCallGoal(Compound call)
    {
        var target = Bindings.Resolve(call.ArgumentSpan[0]);
        var extra = call.ArgumentSpan[1..];
        switch (target)
        {
            case Var:
                throw PrologErrors.InstantiationError();
            case Atom atom:
                return extra.IsEmpty ? atom : new Compound(atom.Name, extra);
            case Compound compound:
                return extra.IsEmpty ? compound : new Compound(compound.Name, [.. compound.ArgumentSpan, .. extra]);
            default:
                throw PrologErrors.TypeError("callable", target);
        }
    }

    private bool Call(Term goal, int depth)
    {
        var indicator = PredicateIndicator.Of(goal);
        if (!this.engine.TryGetPredicate(indicator, out var entry))
        {
            throw PrologErrors.ExistenceError(indicator);
        }
        if (entry is ControlConstruct || indicator.Name.StartsWith('$') || !this.engine.IsTraced(indicator))
        {
            return this.Call(goal, entry, depth, null);
        }

        // A traced call is a box. The choice point below it reports Fail, and the goal after it reports Exit.
        var box = new TraceBox(goal, indicator, depth);
        this.choicePoints.Push(new TraceFailChoicePoint(this.bindings.Mark, box));
        this.goals = new TraceExitGoal(box, this.goals);
        this.Report(TracePort.Call, box, () =>
        {
            if (!this.Call(goal, entry, depth, box))
            {
                this.needBacktrack = true;
            }
        });
        return true;
    }

    private bool Call(Term goal, PredicateEntry entry, int depth, TraceBox? box)
    {
        var indicator = PredicateIndicator.Of(goal);
        var arguments = goal is Compound compound ? compound.Arguments : noArguments;
        return entry switch
        {
            DeterministicBuiltin builtin => this.CallDeterministic(builtin, arguments),
            NondeterministicBuiltin builtin => this.CallIterator(builtin, arguments, box),
            UserPredicate { Table: not null } predicate => this.CallTabled(predicate, goal, depth, box),
            UserPredicate predicate => this.CallUserClauses(predicate.Clauses, goal, depth, box),
            LibraryPredicate predicate => this.CallClauses(predicate.Clauses, goal is Compound call && call.Name != predicate.Name ? call.Rename(predicate.Name) : goal, depth, box),
            ExpandingBuiltin builtin => this.CallExpanding(builtin, arguments),
            ControlConstruct => throw new InvalidOperationException($"The control construct {indicator.Name}/{indicator.Arity} must be handled by the machine."),
        };
    }

    private bool CallUserClauses(ClauseList clauses, Term goal, int depth, TraceBox? box)
    {
        this.currentTable?.Uses.Add(clauses);
        return this.CallClauses(clauses, goal, depth, box);
    }

    private bool CallDeterministic(DeterministicBuiltin builtin, IReadOnlyList<Term> arguments)
    {
        if (!builtin.Predicate(this.context, arguments))
        {
            return false;
        }
        if (this.context.Next is { } next)
        {
            this.context.Next = null;
            this.goals = this.NewCallGoal(next, this.choicePoints.Count, this.goals);
        }
        return true;
    }

    private bool CallExpanding(ExpandingBuiltin builtin, IReadOnlyList<Term> arguments)
    {
        this.goals = this.NewCallGoal(builtin.Predicate(this.context, arguments), this.choicePoints.Count, this.goals);
        return true;
    }

    private bool CallIterator(NondeterministicBuiltin builtin, IReadOnlyList<Term> arguments, TraceBox? box)
    {
        var choicePoint = new IteratorChoicePoint(this.bindings.Mark, this.goals, builtin.Predicate(this.context, arguments).GetEnumerator(), this.running, box);
        this.choicePoints.Push(choicePoint);
        return this.ResumeIterator(choicePoint);
    }

    private bool CallClauses(ClauseList clauses, Term goal, int depth, TraceBox? box)
    {
        var compound = goal as Compound;
        var choicePoint = new ClauseChoicePoint(this.bindings.Mark, this.goals, goal, clauses.Candidates(compound), this.choicePoints.Count, depth, box)
        {
            FirstArgument = compound is not null && Bindings.Resolve(compound.ArgumentSpan[0]) is { } first and not Var ? first : null,
        };
        FindNext(choicePoint);
        if (choicePoint.NextClause is null)
        {
            return clauses.HasRules ? throw NoMatchingRule(goal) : false;
        }
        this.choicePoints.Push(choicePoint);
        return this.ResumeClauses(choicePoint);
    }

    // The choice point must be on top. It is removed when no alternative remains.
    private bool ResumeClauses(ClauseChoicePoint choicePoint)
    {
        this.faultContinuation = choicePoint.Continuation;
        while (choicePoint.NextClause is { } clause)
        {
            FindNext(choicePoint);
            var isLast = choicePoint.NextClause is null;
            if (isLast)
            {
                this.choicePoints.Pop();
            }
            if (clause.Commit is not Commitment.None)
            {
                if (this.TryRule(choicePoint, clause))
                {
                    return true;
                }
                if (isLast)
                {
                    throw NoMatchingRule(choicePoint.Goal);
                }
                continue;
            }
            var (head, body) = clause.Rename(this.bindings);
            if (this.bindings.UnifyHead(choicePoint.Goal, head))
            {
                this.goals = body is Atom { Name: "true" }
                    ? choicePoint.Continuation
                    : new CallGoal(body, choicePoint.CutBarrier, choicePoint.Continuation, choicePoint.Depth + 1);
                return true;
            }
            this.bindings.Woken.Clear();
            if (!isLast)
            {
                this.bindings.UndoTo(choicePoint.Mark);
            }
        }
        return false;
    }

    // Head => Body, and Head, Guard => Body: the head must match the goal without binding anything in it, and then no other clause is tried.
    // The body is (Guard, !, Body), so the guard can still say no.
    private bool TryRule(ClauseChoicePoint choicePoint, Clause clause)
    {
        var serial = this.bindings.LastSerial;
        var (head, body) = clause.Rename(this.bindings);
        if (!this.bindings.MatchHead(choicePoint.Goal, head, serial))
        {
            return false;
        }
        var depth = choicePoint.Depth + 1;
        if (clause.Commit is Commitment.AtOnce)
        {
            this.goals = new CallGoal(body, choicePoint.CutBarrier, choicePoint.Continuation, depth);
            this.CutTo(choicePoint.CutBarrier);
        }
        else
        {
            var (guard, rest) = (((Compound)body).ArgumentSpan[0], ((Compound)body).ArgumentSpan[1]);
            if (choicePoint.NextClause is null)
            {
                // Nothing is left to try when the guard fails, and that is an error, not a failure.
                this.choicePoints.Push(new AlternativeChoicePoint(choicePoint.Mark, new CallGoal(new Compound("throw", NoMatchingRule(choicePoint.Goal).ErrorTerm), 0, choicePoint.Continuation, depth)));
            }
            this.goals = new CallGoal(guard, this.choicePoints.Count, new CutGoal(choicePoint.CutBarrier, new CallGoal(rest, choicePoint.CutBarrier, choicePoint.Continuation, depth)), depth);
        }
        return true;
    }

    // Rules say what is to be done with every call, so a call that none of them matches is an error.
    private static PrologException NoMatchingRule(Term goal) => new(new Compound("error", new Compound("existence_error", new Atom("matching_rule"), goal), new Var("_")));

    // Finds the next clause whose first argument can match.
    private static void FindNext(ClauseChoicePoint choicePoint)
    {
        Clause? clause;
        do
        {
            clause = choicePoint.Clauses.Next(ref choicePoint.NextIndex);
        }
        while (clause is not null && choicePoint.FirstArgument is { } first && !clause.MayMatch(first));
        choicePoint.NextClause = clause;
    }

    // The choice point must be on top. It is removed and disposed when the iterator ends.
    private bool ResumeIterator(IteratorChoicePoint choicePoint)
    {
        this.faultContinuation = choicePoint.Continuation;
        this.running = choicePoint.Indicator;
        while (choicePoint.Iterator.MoveNext())
        {
            if (choicePoint.Iterator.Current)
            {
                this.goals = choicePoint.Continuation;
                if (this.context.IsLast)
                {
                    this.context.IsLast = false;
                    this.choicePoints.Pop();
                    choicePoint.Iterator.Dispose();
                }
                else
                {
                    // The predicate can use a variable that it made for this answer in the next one again.
                    this.choicePoints.Renew(choicePoint);
                }
                return true;
            }
            this.bindings.UndoTo(choicePoint.Mark);

            // An answer that did not fit is not a step of the machine, and there can be endlessly many of them.
            this.cancellationToken.ThrowIfCancellationRequested();
            this.choicePoints.Renew(choicePoint);
        }
        this.choicePoints.Pop();
        choicePoint.Iterator.Dispose();
        return false;
    }

    private bool Backtrack()
    {
        while (this.choicePoints.Count > 0)
        {
            var choicePoint = this.choicePoints.Top;
            this.bindings.UndoTo(choicePoint.Mark);
            var resumed = choicePoint switch
            {
                ClauseChoicePoint { Box: { } box } clauses => this.Redo(box, () => this.ResumeClauses(clauses)),
                IteratorChoicePoint { Box: { } box } iterator => this.Redo(box, () => this.ResumeIterator(iterator)),
                AnswerChoicePoint { Call.Box: { } box } answers => this.Redo(box, () => this.ResumeAnswers(answers)),
                TraceFailChoicePoint fail => this.ReportFail(fail),
                ClauseChoicePoint clauses => this.ResumeClauses(clauses),
                IteratorChoicePoint iterator => this.ResumeIterator(iterator),
                AlternativeChoicePoint alternative => this.ResumeAlternative(alternative),
                NegationChoicePoint negation => this.ResumeNegation(negation),
                AnswerChoicePoint answers => this.ResumeAnswers(answers),
                EvaluationChoicePoint evaluation => this.ResumeEvaluation(evaluation),
                CatchChoicePoint => this.Pop(),
                CleanupChoicePoint cleanup => this.ResumeCleanup(cleanup),
                FindallChoicePoint findall => this.ResumeFindall(findall),
            };
            if (resumed)
            {
                return true;
            }
        }
        return false;
    }

    // Reports Redo, then tries the next alternative of the traced call. Returns true, because the work goes on after the report.
    private bool Redo(TraceBox box, Func<bool> resume)
    {
        this.Report(TracePort.Redo, box, () =>
        {
            if (!resume())
            {
                this.needBacktrack = true;
            }
        });
        return true;
    }

    private bool ReportFail(TraceFailChoicePoint choicePoint)
    {
        this.choicePoints.Pop();
        this.Report(TracePort.Fail, choicePoint.Box, () => this.needBacktrack = true);
        return true;
    }

    // The goal has no more answers, so the cleanup runs, and then the call fails.
    private bool ResumeCleanup(CleanupChoicePoint choicePoint)
    {
        this.choicePoints.Pop();
        this.goals = this.CleanupGoal(choicePoint, new CallGoal(failAtom, 0, choicePoint.Continuation));
        return true;
    }

    private bool ResumeAlternative(AlternativeChoicePoint choicePoint)
    {
        this.choicePoints.Pop();
        if (choicePoint.IsCut)
        {
            return false;
        }
        this.goals = choicePoint.Continuation;
        return true;
    }

    private bool ResumeFindall(FindallChoicePoint choicePoint)
    {
        this.choicePoints.Pop();
        if (!this.bindings.Unify(choicePoint.Bag, ListShape.Build(choicePoint.Results)))
        {
            return false;
        }
        if (choicePoint.IsUncertain)
        {
            this.bindings.MarkUncertain();
        }
        this.goals = choicePoint.Continuation;
        return true;
    }

    private bool Pop()
    {
        this.choicePoints.Pop();
        return false;
    }

    // Looks for an active catch/3 whose catcher unifies with the ball, from the innermost one outward.
    private bool TryCatch(PrologException exception)
    {
        // A ball about a cyclic term, such as type_error(acyclic_term, X) with X = f(X), cannot be copied, so it is used as it is.
        Term ball;
        try
        {
            ball = this.bindings.CopyResolved(exception.ErrorTerm);
        }
        catch (PrologException)
        {
            ball = exception.ErrorTerm;
        }
        for (var goal = this.faultContinuation; goal is not null; goal = goal.Next)
        {
            if (goal is not CatchExitGoal exit)
            {
                continue;
            }
            var index = this.choicePoints.LastIndexOf(exit.ChoicePoint);
            if (index < 0)
            {
                continue;
            }
            this.CutQuietly(index + 1);
            this.bindings.UndoTo(exit.ChoicePoint.Mark);
            this.bindings.Woken.Clear();
            this.choicePoints.Pop();
            this.StopSkippingIfTheBoxIsGone();
            if (this.bindings.Unify(ball, exit.ChoicePoint.Catcher))
            {
                this.goals = new CallGoal(exit.ChoicePoint.Recovery, this.choicePoints.Count, exit.ChoicePoint.Continuation, exit.ChoicePoint.Depth);
                return true;
            }
        }
        return false;
    }

    // An exception can leave the skipped call without its Exit or Fail port. The Fail choice point is then gone too.
    private void StopSkippingIfTheBoxIsGone()
    {
        if (this.skipping is { } box && !this.choicePoints.Exists(choicePoint => choicePoint is TraceFailChoicePoint fail && ReferenceEquals(fail.Box, box)))
        {
            this.skipping = null;
        }
    }

    // Takes away the choice points above the height, and has the cleanups among them run next, before the goals that follow the cut.
    private void CutTo(int height)
    {
        if (this.TakeCleanups(height) is not { } cleanups)
        {
            return;
        }
        for (var i = cleanups.Count - 1; i >= 0; i--)
        {
            this.goals = this.CleanupGoal(cleanups[i], this.goals);
        }
    }

    // For an exception, and for the end of the query, where no goal follows. A cleanup runs as a query of its own, and an error in it does not replace what is going on.
    private void CutQuietly(int height)
    {
        foreach (var cleanup in this.TakeCleanups(height) ?? [])
        {
            // The query may have been stopped. Its cleanup still gets a moment, but not for ever.
            using var limit = new CancellationTokenSource(this.cancellationToken.IsCancellationRequested ? cleanupLimit : Timeout.InfiniteTimeSpan);
            try
            {
                using var machine = new Machine(this.engine, this.bindings.ResolveDeep(cleanup.Cleanup), limit.Token);
                while (machine.Next(null) == MachineStatus.WaitingForTracer)
                {
                    machine.PendingTracerTask!.Wait(limit.Token);
                }
            }
            catch (Exception exception) when (exception is PrologException or OperationCanceledException)
            {
            }
        }
    }

    // The cleanups are in the order in which they run: the one that began last is first. Null when there is none.
    private List<CleanupChoicePoint>? TakeCleanups(int height)
    {
        List<CleanupChoicePoint>? cleanups = null;
        for (var i = this.choicePoints.Count - 1; i >= height; i--)
        {
            switch (this.choicePoints[i])
            {
                case IteratorChoicePoint iterator:
                    iterator.Iterator.Dispose();
                    break;
                case AnswerChoicePoint answers:
                    this.StopReading(answers);
                    break;
                case EvaluationChoicePoint evaluation:
                    this.AbandonEvaluation(evaluation);
                    break;
                case CleanupChoicePoint cleanup:
                    (cleanups ??= []).Add(cleanup);
                    break;
            }
        }
        this.choicePoints.CutTo(height);
        return cleanups;
    }
}

/// <summary>
/// What <see cref="Machine.Next"/> stopped at.
/// </summary>
internal enum MachineStatus
{
    Solution,
    NoMoreSolutions,
    Paused,
    WaitingForTracer,
}

/// <summary>
/// A tracer report that the machine waits for.
/// </summary>
internal sealed record PendingReport(Task<TraceAction> Task, TraceBox Box, TracePort Port, Action Resume);
