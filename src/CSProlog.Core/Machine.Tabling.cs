namespace CSProlog;

/// <content>
/// Tabled predicates: each different call is worked out once, and a call that comes back to itself reads what is known so far. See <see cref="Table"/>.
/// </content>
internal sealed partial class Machine
{
    private readonly Dictionary<Term, Table> unfinishedTables = [];

    // The same, in the order in which they began. Those that wait for each other are finished together.
    private readonly List<Table> tableStack = [];

    // The latest first: what the others wait for was begun after them.
    private readonly PriorityQueue<Table, int> outdatedTables = new();

    // The table whose clauses are running now.
    private Table? currentTable;

    private bool CallTabled(UserPredicate predicate, Term goal, int depth, TraceBox? box)
    {
        var modes = predicate.Table!.Modes;
        var call = this.DescribeCall(goal, modes, box);
        if ((this.engine.Tables.Find(call.Variant) ?? this.unfinishedTables.GetValueOrDefault(call.Variant)) is { } known)
        {
            return this.ReadTable(known, call, this.goals);
        }
        var indicator = PredicateIndicator.Of(goal);
        if (predicate is { IsDynamic: false, Clauses.IsEmpty: true })
        {
            throw PrologErrors.ExistenceError(indicator);
        }
        TableMode?[]? modesOfVariables = null;
        if (call.Given is { } given)
        {
            modesOfVariables = new TableMode?[call.Variables.Count];
            var next = 0;
            foreach (var mode in modes!)
            {
                if (mode.Kind is not TableModeKind.Index)
                {
                    modesOfVariables[call.Variables.IndexOf(given[next++].Variable)] = mode;
                }
            }
        }
        var table = new Table(call.Variant, indicator, predicate, modesOfVariables, this.tableStack.Count, depth, this.engine.Tables.Edits);
        this.tableStack.Add(table);
        this.unfinishedTables.Add(table.Variant, table);
        var evaluation = new EvaluationChoicePoint(this.bindings.Mark, this.goals, table, call, this.currentTable);
        this.choicePoints.Push(evaluation);
        return this.RunTable(evaluation, table);
    }

    // An argument with a mode is always asked for, and what was given is compared with the value that is kept in the end.
    private TableCall DescribeCall(Term goal, TableMode[]? modes, TraceBox? box)
    {
        List<(Var, Term)>? given = null;
        if (modes is not null)
        {
            given = [];
            var arguments = ((Compound)goal).ArgumentSpan.ToArray();
            for (var i = 0; i < arguments.Length; i++)
            {
                if (modes[i].Kind is not TableModeKind.Index)
                {
                    var variable = this.bindings.NewVariable();
                    given.Add((variable, arguments[i]));
                    arguments[i] = variable;
                }
            }
            goal = new Compound(((Compound)goal).Name, arguments);
        }
        var variables = new List<Var>();
        return new(this.Number(goal, variables), variables, given, box);
    }

    // The term with the numbered variables in the place of its own, which are added to the list.
    private Term Number(Term term, List<Var> variables)
    {
        Dictionary<Var, Var>? numbers = null;
        return TermWalker.Map(term, Bindings.Resolve, variable =>
        {
            numbers ??= new(ReferenceEqualityComparer.Instance);
            if (!numbers.TryGetValue(variable, out var numbered))
            {
                numbers.Add(variable, numbered = this.engine.Tables.Numbered(variables.Count));
                variables.Add(variable);
            }
            return numbered;
        });
    }

    // A term with numbered variables gets variables of its own.
    private Term Unnumber(Term term, Dictionary<Var, Var> variables) => TermWalker.Map(term, static term => term, variable =>
    {
        if (!variables.TryGetValue(variable, out var own))
        {
            variables.Add(variable, own = this.bindings.NewVariable());
        }
        return own;
    });

    // Runs the clauses once. Each answer goes into the table and fails, so the machine comes back to the choice point when there are no more.
    private bool RunTable(EvaluationChoicePoint evaluation, Table table)
    {
        table.BeginRun();
        evaluation.Running = table;
        this.currentTable = table;
        this.context.TableUses = table.Uses;
        table.Uses.Add(table.Predicate.Clauses);
        var variables = new Dictionary<Var, Var>(ReferenceEqualityComparer.Instance);
        var goal = this.Unnumber(table.Variant, variables);
        this.goals = new TableAnswerGoal(table, [.. variables.OrderBy(static pair => pair.Key.Serial).Select(static pair => pair.Value)], this.bindings.Uncertainty, evaluation.Continuation);
        this.running = table.Indicator;
        return this.CallClauses(table.Predicate.Clauses, goal, table.Depth, null);
    }

    // The clauses of the running table have no more answers.
    private bool ResumeEvaluation(EvaluationChoicePoint evaluation)
    {
        this.cancellationToken.ThrowIfCancellationRequested();
        this.faultContinuation = evaluation.Continuation;
        var table = evaluation.Table;
        table.Low = Math.Min(table.Low, evaluation.Running!.Low);

        // A table that waits for an earlier one is finished with that. This one is the earliest of those that wait for each other.
        if (table.Low == table.Index)
        {
            if (this.NextOutdated(table.Index) is { } outdated)
            {
                return this.RunTable(evaluation, outdated);
            }
            if (this.StartRound(table))
            {
                return this.RunTable(evaluation, this.NextOutdated(table.Index)!);
            }
            this.FinishTables(table.Index);
        }
        this.LeaveEvaluation(evaluation);
        this.choicePoints.Pop();
        return this.ReadTable(table, evaluation.Call, evaluation.Continuation);
    }

    private void LeaveEvaluation(EvaluationChoicePoint evaluation)
    {
        this.currentTable = evaluation.Parent;
        this.context.TableUses = evaluation.Parent?.Uses;
    }

    private Table? NextOutdated(int from)
    {
        while (this.outdatedTables.TryPeek(out var table, out _))
        {
            var isDone = !table.IsOutdated || table.IsFinished || table.IsAbandoned;
            if (!isDone && table.Index < from)
            {
                return null;
            }
            this.outdatedTables.Dequeue();
            if (!isDone)
            {
                return table;
            }
        }
        return null;
    }

    private void MarkOutdated(Table table)
    {
        if (!table.IsOutdated)
        {
            table.IsOutdated = true;
            this.outdatedTables.Enqueue(table, -table.Index);
        }
    }

    // Rules that go round through a negation, such as win(X) :- move(X, Y), \+ win(Y), have the well-founded model as their meaning, and it is found in rounds.
    // Each round works all of these tables out anew, with the answers of the round before in the place of what a negation asks for. An answer is then certain, uncertain, or
    // no answer. In the first round, every such negation is uncertain. More becomes certain with each round, until one changes nothing.
    // What a condition, a findall/3, or a call before a cut reads takes part too. Nothing can be uncertain there, so the first round reads what is known so far, and the
    // answers count only when a round that reads all of them comes to the same ones again.
    private bool StartRound(Table first)
    {
        var tables = this.tableStack[first.Index..];
        if (!tables.Exists(static table => table.UsesEstimate) || tables.TrueForAll(static table => table.IsSettled))
        {
            return false;
        }
        if (tables.Exists(static table => table.NeedsNegation) && tables.Find(static table => table.Modes is not null) is { } moded)
        {
            throw Unfinished(moded, "a rule asks for the negation of what depends on it, and one of the predicates in this keeps only the best answer");
        }

        // Each round settles at least one answer, or something else than a negation makes the rules take answers back.
        var isOscillating = tables.TrueForAll(static table => table.IsBackAgain);
        if (isOscillating || ++first.Rounds > 2 * tables.Sum(static table => table.Answers.Count + (table.Estimate?.Count ?? 0)) + 4)
        {
            throw Unfinished(first, "a rule asks for all answers of what depends on it, in findall/3, in a condition, or before a cut");
        }
        foreach (var table in tables)
        {
            table.BeginRound();
            this.MarkOutdated(table);
        }
        return true;
    }

    private void FinishTables(int from)
    {
        var tables = this.tableStack[from..];
        foreach (var table in tables)
        {
            // The last run had every answer to read, so an answer that it did not come to was made from something that is gone. There is no telling what else followed from it.
            var all = table.Modes?.Select(static (mode, place) => (mode, place)).Aggregate(0UL, static (all, item) => item.mode is null ? all : all | PlaceBit(item.place)) ?? 0;
            if (table.Run > 1 && table.Answers.Exists(answer => !answer.IsReplaced && (answer.Run != table.Run || answer.Confirmed != all)))
            {
                throw Unfinished(table, tables.Exists(static table => table.Modes is not null)
                    ? "an answer came from a value that a better one has replaced, so this predicate has to keep only the best answer too, such as :- table path(_, _, min)"
                    : "a rule gave an answer and did not give it again, so it depends on something that changes while it runs");
            }
        }
        var basis = BasisOf(tables);
        foreach (var table in tables)
        {
            table.Finish(basis);
            table.Uses.Clear();
            this.unfinishedTables.Remove(table.Variant);
            this.engine.Tables.Add(table);
        }
        this.tableStack.RemoveRange(from, tables.Count);
    }

    // Many tables come from the same few predicates, so they share what says so.
    private static TableBasis BasisOf(List<Table> tables)
    {
        var lists = new HashSet<ClauseList>(ReferenceEqualityComparer.Instance);
        TableBasis? largest = null;
        foreach (var table in tables)
        {
            lists.UnionWith(table.Uses.Lists);
            foreach (var basis in table.Uses.Bases)
            {
                lists.UnionWith(basis.Lists);
                largest = largest is null || basis.Lists.Length > largest.Lists.Length ? basis : largest;
            }
        }
        return largest is not null && largest.Lists.Length == lists.Count ? largest : new([.. lists], tables[0].StartedAt);
    }

    private static PrologException Unfinished(Table table, string reason) => new(new Compound("error",
        new Compound("permission_error", new Atom("complete"), new Atom("table"), table.Indicator.ToTerm()),
        new Compound("context", table.Indicator.ToTerm(), new Atom(reason))));

    private static ulong PlaceBit(int place) => 1UL << (place & 63);

    // The answers of a finished table are there like facts. Those of an unfinished one are read as far as there are any.
    private bool ReadTable(Table table, TableCall call, Goal? continuation)
    {
        this.goals = continuation;
        if (table.IsFinished)
        {
            this.currentTable?.Uses.Add(table.Basis!);
            return this.ReadAnswers(new(this.bindings.Mark, continuation, table, table.Answers, call, null));
        }
        var reader = this.currentTable!;
        reader.Low = Math.Min(reader.Low, table.Low);

        // No answer yet does not say that there is none, so what decides something by the lack of an answer looks at the round before.
        var (negation, needsAll) = FindDecision(continuation);
        reader.UsesEstimate |= needsAll;
        reader.NeedsNegation |= negation is not null;
        if (needsAll && table.Estimate is { } estimate)
        {
            return this.ReadAnswers(new(this.bindings.Mark, continuation, table, estimate, call, null));
        }
        if (negation is null)
        {
            return this.ReadAnswers(new(this.bindings.Mark, continuation, table, table.Answers, call, reader));
        }
        negation.ChoicePoint.IsUncertain = true;
        this.CutQuietly(negation.Height + 1);
        return false;
    }

    // Whether the lack of an answer to a call can decide something, within the clauses of the table that is being worked out, and the innermost negation where it does.
    private static (NegationExitGoal? Negation, bool NeedsAll) FindDecision(Goal? continuation)
    {
        var needsAll = false;
        for (var goal = continuation; goal is not (null or TableAnswerGoal or TableMergeGoal); goal = goal.Next)
        {
            if (goal is NegationExitGoal negation)
            {
                return (negation, true);
            }
            needsAll = needsAll || goal is CutGoal or SoftCutGoal or FindallCollectGoal || (goal is CallGoal call && HasCut(call.Term));
        }
        return (null, needsAll);
    }

    // A cut that is still to come in the clause. One inside call/1, or in a goal that was given as a variable, removes no other clause.
    private static bool HasCut(Term body)
    {
        while (body is Compound { Name: "," or ";" or "->" or "*->", ArgumentSpan.Length: 2 } control)
        {
            if (HasCut(control.ArgumentSpan[0]))
            {
                return true;
            }
            body = control.ArgumentSpan[1];
        }
        return body is Atom { Name: "!" };
    }

    private bool ReadAnswers(AnswerChoicePoint choicePoint)
    {
        this.choicePoints.Push(choicePoint);
        return this.ResumeAnswers(choicePoint);
    }

    // The choice point must be on top. It is removed when no more answers can come.
    private bool ResumeAnswers(AnswerChoicePoint choicePoint)
    {
        this.faultContinuation = choicePoint.Continuation;
        this.running = choicePoint.Table.Indicator;
        while (choicePoint.Position < choicePoint.Answers.Count)
        {
            var answer = choicePoint.Answers[choicePoint.Position++];
            if (choicePoint.Reader is not null && answer.IsReplaced)
            {
                choicePoint.Skipped++;
                continue;
            }
            var isLast = choicePoint.Reader is null && choicePoint.Position == choicePoint.Answers.Count;
            if (isLast)
            {
                this.choicePoints.Pop();
            }
            if (this.TakeAnswer(choicePoint, answer))
            {
                return true;
            }
            this.bindings.Woken.Clear();
            if (isLast)
            {
                return false;
            }
            this.bindings.UndoTo(choicePoint.Mark);
            this.cancellationToken.ThrowIfCancellationRequested();
        }
        if (choicePoint.Reader is { } reader)
        {
            choicePoint.Table.Leave(reader, atEnd: true);
        }
        this.choicePoints.Pop();
        return false;
    }

    private bool TakeAnswer(AnswerChoicePoint choicePoint, TableAnswer answer)
    {
        var own = answer.IsGround ? null : new Dictionary<Var, Var>(ReferenceEqualityComparer.Instance);
        var variables = choicePoint.Call.Variables;
        for (var i = 0; i < variables.Count; i++)
        {
            if (!this.bindings.Unify(variables[i], own is null ? answer.Values[i] : this.Unnumber(answer.Values[i], own)))
            {
                return false;
            }
        }
        foreach (var (variable, given) in choicePoint.Call.Given ?? [])
        {
            if (!this.bindings.Unify(given, variable))
            {
                return false;
            }
        }
        if (answer.IsUncertain)
        {
            this.bindings.MarkUncertain();
        }
        this.goals = answer.Residue is null ? choicePoint.Continuation : this.NewCallGoal(this.Unnumber(answer.Residue, own!), this.choicePoints.Count, choicePoint.Continuation);
        return true;
    }

    // A reader that was cut off keeps what it has read. That still holds unless something better has come in its place since.
    private void StopReading(AnswerChoicePoint choicePoint)
    {
        if (choicePoint.Reader is not { } reader || choicePoint.Table.IsFinished)
        {
            return;
        }
        if (choicePoint.Answers.Take(choicePoint.Position).Count(static answer => answer.IsReplaced) > choicePoint.Skipped)
        {
            this.MarkOutdated(reader);
            return;
        }
        choicePoint.Table.Leave(reader, atEnd: false);
    }

    // An exception leaves the evaluation, or the query ends. What was begun in it is of no use any more.
    private void AbandonEvaluation(EvaluationChoicePoint evaluation)
    {
        this.LeaveEvaluation(evaluation);
        for (var i = this.tableStack.Count - 1; i >= evaluation.Table.Index; i--)
        {
            this.tableStack[i].IsAbandoned = true;
            this.unfinishedTables.Remove(this.tableStack[i].Variant);
        }
        this.tableStack.RemoveRange(evaluation.Table.Index, this.tableStack.Count - evaluation.Table.Index);
    }

    private bool StepTableAnswer(TableAnswerGoal goal)
    {
        var table = goal.Table;
        var isUncertain = this.bindings.Uncertainty > goal.Uncertainty;
        Term? residue = null;
        if (this.bindings.HasAttributes && AttributeBuiltins.Residue(this.context, goal.Variables) is { Count: > 0 } goals)
        {
            residue = goals.Aggregate(static (before, next) => new Compound(",", before, next));
        }
        var left = new List<Var>();
        var values = new Term[goal.Variables.Length];
        if (values.Length == 1 && residue is null)
        {
            values[0] = this.Number(goal.Variables[0], left);
        }
        else if (values.Length > 0)
        {
            // All at once, because they can share variables.
            var together = ((Compound)this.Number(new Compound(",", [.. goal.Variables, residue ?? trueAtom]), left)).ArgumentSpan;
            together[..^1].CopyTo(values);
            residue = residue is null ? null : together[^1];
        }
        var answer = new TableAnswer(values, residue, left.Count == 0, isUncertain);
        if (table.Modes is null)
        {
            var key = values.Length == 1 && residue is null ? values[0] : KeyOf([.. values, residue ?? trueAtom]);
            if (table.Find(key) is { } known && (isUncertain || !known.IsUncertain))
            {
                known.Run = table.Run;
                return false;
            }
            this.AddAnswer(table, key, answer);
            return false;
        }
        return this.StepModedAnswer(goal, answer);
    }

    private static Term KeyOf(Term[] values) => values.Length == 0 ? trueAtom : new Compound(",", values);

    private void AddAnswer(Table table, Term key, TableAnswer answer)
    {
        answer.Run = table.Run;
        foreach (var reader in table.Add(key, answer))
        {
            this.MarkOutdated(reader);
        }
    }

    // The variables without a mode are the key, and for each of the others one value is kept.
    private bool StepModedAnswer(TableAnswerGoal goal, TableAnswer answer)
    {
        var (table, modes) = (goal.Table, goal.Table.Modes!);
        var key = KeyOf([.. answer.Values.Where((_, place) => modes[place] is null)]);
        if (table.Find(key) is not { } known)
        {
            this.Keep(table, key, null, answer, answer.Values);
            return false;
        }
        var merged = answer.Values.ToArray();
        Term? joins = null;
        for (var i = 0; i < merged.Length; i++)
        {
            var (kept, value) = (known.Values[i], answer.Values[i]);
            switch (modes[i])
            {
                case { Kind: TableModeKind.Least }:
                    merged[i] = TermOrder.Compare(this.bindings, value, kept) < 0 ? value : kept;
                    break;
                case { Kind: TableModeKind.Greatest }:
                    merged[i] = TermOrder.Compare(this.bindings, value, kept) > 0 ? value : kept;
                    break;
                case { Kind: TableModeKind.First }:
                    merged[i] = kept;
                    break;
                case { Predicate: { } predicate, Kind: var kind }:
                    var (one, other, result) = (this.Unnumber(kept, NewNames()), this.Unnumber(value, NewNames()), this.bindings.NewVariable());
                    Term join = kind is TableModeKind.Join ? new Compound(predicate, one, other, result)
                        : new Compound(";", new Compound("->", new Compound(predicate, one, other), new Compound("=", result, other)), new Compound("=", result, one));
                    merged[i] = result;
                    joins = joins is null ? join : new Compound(",", joins, join);
                    break;
            }
        }
        if (joins is null)
        {
            this.Keep(table, key, known, answer, merged);
            return false;
        }
        this.goals = this.NewCallGoal(new Compound("once", joins), this.choicePoints.Count, new TableMergeGoal(table, key, answer, merged, goal.Next));
        return true;

        static Dictionary<Var, Var> NewNames() => new(ReferenceEqualityComparer.Instance);
    }

    private bool StepTableMerge(TableMergeGoal goal)
    {
        var values = Array.ConvertAll(goal.Values, value => this.Number(value, []));
        this.Keep(goal.Table, goal.Key, goal.Table.Find(goal.Key), goal.Answer, values);
        return false;
    }

    // Keeps the values in the place of those that were known, if they are others, and notes which of them the new answer has.
    private void Keep(Table table, Term key, TableAnswer? known, TableAnswer answer, Term[] values)
    {
        var confirmed = known?.Run == table.Run ? known.Confirmed : 0;
        for (var i = 0; i < values.Length; i++)
        {
            if (table.Modes![i] is { Kind: var kind } && (kind is not (TableModeKind.Least or TableModeKind.Greatest) || values[i].Equals(answer.Values[i])))
            {
                confirmed |= PlaceBit(i);
            }
        }
        if (known is not null && values.SequenceEqual(known.Values) && (answer.IsUncertain || !known.IsUncertain))
        {
            known.Run = table.Run;
            known.Confirmed = confirmed;
            return;
        }
        this.AddAnswer(table, key, new(values, answer.Residue, answer.Residue is null && !Array.Exists(values, TermWalker.ContainsVariable), answer.IsUncertain) { Confirmed = confirmed });
    }
}
