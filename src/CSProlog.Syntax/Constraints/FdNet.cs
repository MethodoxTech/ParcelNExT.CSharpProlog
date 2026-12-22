using System.Numerics;

namespace CSProlog;

/// <summary>
/// The constrained variables and the rules between them, as far as a call has to do with them, and the work of following what a change leads to.
/// </summary>
/// <remarks>
/// <para>Between calls everything is in the attributes of the variables, under <see cref="Module"/>: the domain, and a list of the rules a variable is in.
/// A rule there is the term <c>'$fd'(Rule, State, Arguments...)</c>, so that copying a variable copies what holds for it. A net takes what it needs from
/// them, works on objects of its own, and writes back what has changed when it is done (<see cref="Commit"/>). When it finds that the rules cannot hold
/// together nothing has been written, and the call just fails.</para>
/// <para>Following the rules never has to find every contradiction, only every one between values: a rule whose variables all have a value says for certain
/// whether it holds. That leaves room to stop early where the bounds of large or endless domains would otherwise creep on step by step.</para>
/// </remarks>
internal sealed class FdNet(PredicateContext context)
{
    public const string Module = "clpfd";

    private const string RuleName = "$fd";
    private const string DomainName = "$fd_domain";
    private const string DeadName = "dead";

    // How often one variable may wake its rules in one call by moving a bound while the other side has no end, and by moving one at all, before it takes more to wake them.
    private const int EndlessMoves = 4;
    private const int Moves = 1000;

    private readonly Dictionary<Var, FdCell> cells = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Compound, FdLink> links = new(ReferenceEqualityComparer.Instance);
    private readonly Queue<FdLink> soon = [];
    private readonly Queue<FdLink> late = [];
    private readonly List<FdCell> touched = [];
    private readonly List<FdLink> settled = [];
    private readonly List<FdLink> added = [];
    private readonly List<(FdCell? Cell, IntegerSet? Domain, FdLink? Link)> trail = [];
    private int steps;

    public PredicateContext Context => context;

    // While a search runs, changes are kept to be undone, and nothing slows down: every domain it chooses from has an end.
    public bool IsSearching { get; set; }

    // While an answer is told, rules are only asked whether they are settled, and every domain stays as it is.
    public bool IsTelling { get; init; }

    public int Mark => this.trail.Count;

    public IEnumerable<FdCell> Cells => this.cells.Values;

    public IEnumerable<FdLink> Links => this.links.Values;

    // What a term stands for: a number, or a variable with its domain.
    public FdCell CellOf(Term term)
    {
        switch (context.Resolve(term))
        {
            case Integer integer:
                return new FdCell(integer, IntegerSet.Of(integer.Value));
            case Var variable:
                if (!this.cells.TryGetValue(variable, out var cell))
                {
                    var (domain, links) = Read(context, variable);
                    cell = new FdCell(variable, domain ?? IntegerSet.All) { IsNew = domain is null, LinkTerms = links };
                    this.cells.Add(variable, cell);
                }
                return cell;
            case var other:
                throw PrologErrors.TypeError("integer", context.ResolveDeep(other));
        }
    }

    public FdCell NewCell(IntegerSet? domain = null)
    {
        var cell = this.CellOf(context.NewVariable());
        cell.Domain = domain ?? IntegerSet.All;
        this.Touch(cell);
        return cell;
    }

    public static FdCell Constant(BigInteger value) => new(new Integer(value), IntegerSet.Of(value));

    // The domain and the rules in an attribute. No domain when the variable has none.
    public static (IntegerSet? Domain, Term Links) Read(PredicateContext context, Var variable)
        => Attribute.Find(variable.Attributes, Module) is { } value ? Read(context, value) : (null, new Atom(Atom.EmptyListName));

    public static (IntegerSet Domain, Term Links) Read(PredicateContext context, Term attribute)
        => context.Resolve(attribute) is Compound { Name: DomainName, ArgumentSpan: [Opaque { Value: IntegerSet domain }, var links] }
            ? (domain, links)
            : throw PrologErrors.TypeError(Module, context.ResolveDeep(attribute));

    // The rules in the list that may still have something to say.
    public static IEnumerable<(FdRule Rule, Compound Term)> RulesIn(PredicateContext context, Term links)
        => ListShape.Of(context, links).Items.Select(context.Resolve).OfType<Compound>().Where(link => context.Resolve(link.ArgumentSpan[1]) is Var).Select(static link => ((FdRule)((Opaque)link.ArgumentSpan[0]).Value, link));

    // Adds a rule. It is not looked at until the net is asked to propagate.
    public void Add(FdRule rule, params ReadOnlySpan<FdCell> over)
    {
        var (own, cells) = rule.Merge(over.ToArray());
        if (own is null)
        {
            return;
        }
        var link = new FdLink(own, cells, null);
        this.added.Add(link);
        foreach (var cell in cells)
        {
            // A variable can be in a rule twice, and the rule is in its list once.
            if (cell.Variable is not null && (cell.Links is not { Count: > 0 } known || !ReferenceEquals(known[^1], link)))
            {
                this.LinksOf(cell).Add(link);
            }
        }
        this.Enqueue(link);
    }

    // Has every rule of an attribute looked at, whose variable has just got a value or become the same as another.
    public void Wake(Term links)
    {
        foreach (var (_, term) in RulesIn(context, links))
        {
            this.Enqueue(this.LinkOf(term));
        }
    }

    // Gives a variable what another one had that it has become.
    public void Join(FdCell cell, Term links)
    {
        var known = this.LinksOf(cell);
        foreach (var (_, term) in RulesIn(context, links))
        {
            var link = this.LinkOf(term);
            if (!known.Contains(link))
            {
                known.Add(link);
                cell.HasMoreLinks = true;
            }
        }
        this.Touch(cell);
    }

    // Everything that has to do with the cells, and with what has to do with that, all of it to be looked at. For a search, which needs the whole.
    public void Load(IEnumerable<FdCell> from)
    {
        var seen = new HashSet<FdCell>(from);
        var pending = new Queue<FdCell>(seen);
        while (pending.TryDequeue(out var cell))
        {
            foreach (var link in this.LinksOf(cell))
            {
                this.Enqueue(link);
                foreach (var next in link.Cells)
                {
                    if (next.Variable is not null && seen.Add(next))
                    {
                        pending.Enqueue(next);
                    }
                }
            }
        }
    }

    // Follows the rules until none has anything to add. False when they cannot hold together.
    public bool Propagate()
    {
        while (this.soon.TryDequeue(out var link) || this.late.TryDequeue(out link))
        {
            link.IsQueued = false;
            if (link.IsDead)
            {
                continue;
            }
            if ((++this.steps & 63) == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
            }
            if (!link.Rule.Propagate(this, link))
            {
                this.Forget();
                return false;
            }
        }
        return true;
    }

    // Takes back what a search tried since the mark.
    public void UndoTo(int mark)
    {
        for (var i = this.trail.Count - 1; i >= mark; i--)
        {
            var (cell, domain, link) = this.trail[i];
            if (cell is not null)
            {
                cell.Domain = domain!;
            }
            else
            {
                link!.IsDead = false;
            }
        }
        this.trail.RemoveRange(mark, this.trail.Count - mark);
    }

    // Takes back everything since the mark, and gives what it takes to have it again.
    public List<(FdCell? Cell, IntegerSet? Domain, FdLink? Link)> Rewind(int mark)
    {
        var steps = new List<(FdCell? Cell, IntegerSet? Domain, FdLink? Link)>();
        for (var i = this.trail.Count - 1; i >= mark; i--)
        {
            steps.Add((this.trail[i].Cell, this.trail[i].Cell?.Domain, this.trail[i].Link));
            this.UndoTo(i);
        }
        steps.Reverse();
        return steps;
    }

    public void Replay(List<(FdCell? Cell, IntegerSet? Domain, FdLink? Link)> steps)
    {
        foreach (var (cell, domain, link) in steps)
        {
            this.trail.Add((cell, cell?.Domain, link));
            if (cell is not null)
            {
                cell.Domain = domain!;
            }
            else
            {
                link!.IsDead = true;
            }
        }
    }

    // The rule holds whatever comes, so it need not be looked at again.
    public bool Settle(FdLink link)
    {
        if (!link.IsDead)
        {
            link.IsDead = true;
            if (this.IsSearching)
            {
                this.trail.Add((null, null, link));
            }
            else
            {
                this.settled.Add(link);
            }
        }
        return true;
    }

    // Each of these leaves a cell fewer values, and is false when it has none left.
    public bool Restrict(FdCell cell, IntegerSet domain)
    {
        var next = cell.Domain.Intersect(domain);
        return ReferenceEquals(next, cell.Domain) || this.Change(cell, next);
    }

    public bool AtLeast(FdCell cell, Edge low) => cell.Domain.Min >= low || this.Change(cell, cell.Domain.AtLeast(low));

    public bool AtMost(FdCell cell, Edge high) => cell.Domain.Max <= high || this.Change(cell, cell.Domain.AtMost(high));

    public bool Fix(FdCell cell, BigInteger value) => cell.IsFixed ? cell.Value == value : cell.Domain.Contains(value) && this.Change(cell, IntegerSet.Of(value));

    public bool Remove(FdCell cell, BigInteger value) => cell.IsFixed ? cell.Value != value : !cell.Domain.Contains(value) || this.Change(cell, cell.Domain.Without(value));

    // Writes back what has changed, in terms of the query. A variable with one value left gets it.
    public void Commit()
    {
        foreach (var link in this.added)
        {
            if (!link.IsDead)
            {
                var arguments = new Term[link.Cells.Length + 2];
                arguments[0] = new Opaque(link.Rule);
                arguments[1] = context.NewVariable();
                for (var i = 0; i < link.Cells.Length; i++)
                {
                    arguments[i + 2] = link.Cells[i].IsFixed ? new Integer(link.Cells[i].Value) : link.Cells[i].Term;
                }
                link.Term = Compound.CreateOwned(RuleName, arguments);
                foreach (var cell in link.Cells)
                {
                    if (!cell.IsFixed)
                    {
                        cell.HasMoreLinks = true;
                        this.Touch(cell);
                    }
                }
            }
        }
        foreach (var link in this.settled)
        {
            if (link.Term is { } term)
            {
                context.Unify(term.ArgumentSpan[1], new Atom(DeadName));
            }
        }
        this.CommitCells();
    }

    // What a search has found: only the values and the domains. Its rules come alive again when it goes on.
    public void CommitCells()
    {
        foreach (var cell in this.touched)
        {
            var variable = cell.Variable!;
            if (cell.IsFixed)
            {
                // Its rules have been followed already, so the attribute goes first, which would have them followed again.
                if (!cell.IsNew)
                {
                    context.Bindings.SetAttribute(variable, Module, null);
                }
                context.Unify(variable, new Integer(cell.Value));
            }
            else
            {
                var links = cell.LinkTerms;
                if (cell.HasMoreLinks)
                {
                    links = ListShape.Build(cell.Links!.Where(static link => link is { IsDead: false, Term: not null }).Select(static link => link.Term!));
                }
                context.Bindings.SetAttribute(variable, Module, Compound.CreateOwned(DomainName, [new Opaque(cell.Domain), links]));
            }
        }
    }

    // Of the search too: what it starts from may already differ from what the variables have.
    public void Touch(FdCell cell)
    {
        if (!cell.IsTouched && cell.Variable is not null)
        {
            cell.IsTouched = true;
            this.touched.Add(cell);
        }
    }

    // The rules a cell is in, the last one added last.
    public List<FdLink> LinksOf(FdCell cell)
    {
        if (cell.Links is null)
        {
            // Those of a variable that is in many rules are looked up while they are read, so the list is there first.
            var links = new List<FdLink>();
            cell.Links = links;
            foreach (var (_, term) in RulesIn(context, cell.LinkTerms))
            {
                links.Add(this.LinkOf(term));
            }
        }
        return cell.Links;
    }

    private FdLink LinkOf(Compound term)
    {
        if (!this.links.TryGetValue(term, out var link))
        {
            var cells = new FdCell[term.ArgumentSpan.Length - 2];
            for (var i = 0; i < cells.Length; i++)
            {
                cells[i] = this.CellOf(term.ArgumentSpan[i + 2]);
            }

            // Two of its variables can have become the same one since.
            var (rule, merged) = ((FdRule)((Opaque)term.ArgumentSpan[0]).Value).Merge(cells);
            link = new FdLink(rule ?? FdRule.Always, merged, term);
            this.links.Add(term, link);
        }
        return link;
    }

    private bool Change(FdCell cell, IntegerSet next)
    {
        if (next.IsEmpty)
        {
            return false;
        }
        var previous = cell.Domain;
        if (cell.Variable is null || this.IsTelling)
        {
            // Of a number there is nothing to leave out but the number itself.
            return true;
        }
        if (this.IsSearching)
        {
            this.trail.Add((cell, previous, null));
        }
        cell.Domain = next;
        this.Touch(cell);

        var change = next.IsSingle ? FdChange.Value : next.Min != previous.Min || next.Max != previous.Max ? FdChange.Bound : FdChange.Domain;
        if (change is FdChange.Bound && !this.IsSearching)
        {
            var isEndless = !next.IsFinite && previous.Min.IsFinite == next.Min.IsFinite && previous.Max.IsFinite == next.Max.IsFinite;
            if (++cell.Moves > Moves || (isEndless && cell.Moves > EndlessMoves))
            {
                return true;
            }
        }
        foreach (var link in this.LinksOf(cell))
        {
            if (!link.IsDead && !link.IsQueued && link.Rule.WakesOn <= change)
            {
                this.Enqueue(link);
            }
        }
        return true;
    }

    private void Enqueue(FdLink link)
    {
        if (!link.IsQueued && !link.IsDead)
        {
            link.IsQueued = true;
            (link.Rule.IsCostly ? this.late : this.soon).Enqueue(link);
        }
    }

    private void Forget()
    {
        foreach (var queue in (ReadOnlySpan<Queue<FdLink>>)[this.soon, this.late])
        {
            while (queue.TryDequeue(out var link))
            {
                link.IsQueued = false;
            }
        }
    }
}

/// <summary>
/// A variable in a net, or a number where a variable could stand.
/// </summary>
internal sealed class FdCell(Term term, IntegerSet domain)
{
    public Term Term { get; } = term;

    // Null for a number.
    public Var? Variable { get; } = term as Var;

    public IntegerSet Domain { get; set; } = domain;

    public bool IsFixed => this.Domain.IsSingle;

    public BigInteger Value => this.Domain.Min.Value;

    // The variable had no domain before.
    public bool IsNew { get; init; }

    public Term LinkTerms { get; init; } = new Atom(Atom.EmptyListName);

    // The rules it is in, once they were asked for.
    public List<FdLink>? Links { get; set; }

    public bool HasMoreLinks { get; set; }

    public bool IsTouched { get; set; }

    public int Moves { get; set; }

    // Its number in the problem that is given to a solver.
    public int Index { get; set; } = -1;
}

/// <summary>
/// A rule between some cells.
/// </summary>
internal sealed class FdLink(FdRule rule, FdCell[] cells, Compound? term)
{
    public FdRule Rule { get; } = rule;

    public FdCell[] Cells { get; } = cells;

    // As it is in the attributes. Null until a new rule is written there.
    public Compound? Term { get; set; } = term;

    public bool IsQueued { get; set; }

    // It holds whatever comes.
    public bool IsDead { get; set; }
}

/// <summary>
/// What happened to a domain, the least first: every one is also those before it.
/// </summary>
internal enum FdChange
{
    Domain,
    Bound,
    Value,
}
