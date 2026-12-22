using System.Numerics;

namespace CSProlog;

/// <summary>
/// No two of the variables are the same.
/// </summary>
/// <param name="isStrong">Whether to find every value that cannot be had, as <c>all_distinct/1</c> does, rather than only those that another variable has.</param>
internal sealed class DifferentRule(bool isStrong) : FdRule
{
    // Larger domains are not worth pairing up: with so many values to choose from they hardly ever get in one another's way.
    private const int ManyValues = 4096;

    public override FdChange WakesOn => isStrong ? FdChange.Domain : FdChange.Value;

    public override bool IsCostly => isStrong;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var cells = link.Cells;
        var open = new List<FdCell>();
        var taken = new HashSet<BigInteger>();
        var pending = new Queue<BigInteger>();
        foreach (var cell in cells)
        {
            if (!cell.IsFixed)
            {
                open.Add(cell);
            }
            else if (taken.Add(cell.Value))
            {
                pending.Enqueue(cell.Value);
            }
            else
            {
                return false;
            }
        }
        while (pending.TryDequeue(out var value))
        {
            for (var i = open.Count - 1; i >= 0; i--)
            {
                var cell = open[i];
                if (!net.Remove(cell, value))
                {
                    return false;
                }
                if (cell.IsFixed)
                {
                    open.RemoveAt(i);
                    if (!taken.Add(cell.Value))
                    {
                        return false;
                    }
                    pending.Enqueue(cell.Value);
                }
            }
        }
        if (open.Count <= 1)
        {
            // One that is twice in the list differs from nothing, itself included.
            return net.Settle(link);
        }
        for (var i = 0; i < open.Count; i++)
        {
            if (open.IndexOf(open[i]) != i)
            {
                return false;
            }
        }
        return !isStrong || open.Exists(static cell => !cell.Domain.IsFinite) || Pair(net, open);
    }

    // Régin's filter (1994): pair every variable with a value of its own. A value that is in no such pairing is left out, which is one that is neither in
    // the pairing found, nor on a cycle that goes over to another pairing, nor reached from a value that is left over.
    private static bool Pair(FdNet net, List<FdCell> cells)
    {
        var numbers = new Dictionary<BigInteger, int>();
        var values = new List<BigInteger>();
        var choices = new int[cells.Count][];
        for (var i = 0; i < cells.Count; i++)
        {
            if (cells[i].Domain.Size > ManyValues)
            {
                return true;
            }
            var own = new List<int>();
            foreach (var value in cells[i].Domain.Values())
            {
                if (!numbers.TryGetValue(value, out var number))
                {
                    number = values.Count;
                    numbers.Add(value, number);
                    values.Add(value);
                }
                own.Add(number);
            }
            choices[i] = [.. own];
        }
        if (values.Count < cells.Count)
        {
            return false;
        }
        var (valueOf, ownerOf) = (new int[cells.Count], new int[values.Count]);
        Array.Fill(valueOf, -1);
        Array.Fill(ownerOf, -1);
        var visited = new int[values.Count];
        for (var i = 0; i < cells.Count; i++)
        {
            if (!TryPair(i, i + 1))
            {
                return false;
            }
        }

        // The graph goes from a variable to the values it could have instead, and from a value to the variable that has it. Components by Tarjan's method, without recursion.
        var count = cells.Count + values.Count;
        var (index, low, component) = (new int[count], new int[count], new int[count]);
        Array.Fill(component, -1);
        var (next, components) = (1, 0);
        var stack = new Stack<int>();
        var work = new Stack<(int Node, int Edge)>();
        for (var root = 0; root < cells.Count; root++)
        {
            if (index[root] != 0)
            {
                continue;
            }
            work.Push((root, 0));
            while (work.TryPop(out var frame))
            {
                var (node, edge) = frame;
                if (edge == 0)
                {
                    index[node] = low[node] = next++;
                    stack.Push(node);
                }
                var target = -1;
                if (node < cells.Count)
                {
                    if (edge > 0)
                    {
                        low[node] = Math.Min(low[node], low[cells.Count + choices[node][edge - 1]]);
                    }
                    while (edge < choices[node].Length)
                    {
                        var value = cells.Count + choices[node][edge++];
                        if (index[value] == 0)
                        {
                            target = value;
                            break;
                        }
                        if (component[value] < 0)
                        {
                            low[node] = Math.Min(low[node], index[value]);
                        }
                    }
                }
                else if (ownerOf[node - cells.Count] is >= 0 and var owner)
                {
                    if (edge == 0)
                    {
                        edge = 1;
                        if (index[owner] == 0)
                        {
                            target = owner;
                        }
                        else if (component[owner] < 0)
                        {
                            low[node] = Math.Min(low[node], index[owner]);
                        }
                    }
                    else
                    {
                        low[node] = Math.Min(low[node], low[owner]);
                    }
                }
                if (target >= 0)
                {
                    work.Push((node, edge));
                    work.Push((target, 0));
                    continue;
                }
                if (low[node] == index[node])
                {
                    int member;
                    do
                    {
                        member = stack.Pop();
                        component[member] = components;
                    }
                    while (member != node);
                    components++;
                }
            }
        }

        // What a value that is left over can be swapped for: from it to those that could have it, and on to what they have.
        var isFree = new bool[values.Count];
        var having = new List<int>[values.Count];
        for (var i = 0; i < cells.Count; i++)
        {
            foreach (var value in choices[i])
            {
                (having[value] ??= []).Add(i);
            }
        }
        var free = new Queue<int>();
        for (var value = 0; value < values.Count; value++)
        {
            if (ownerOf[value] < 0)
            {
                isFree[value] = true;
                free.Enqueue(value);
            }
        }
        while (free.TryDequeue(out var value))
        {
            foreach (var cell in having[value])
            {
                if (!isFree[valueOf[cell]])
                {
                    isFree[valueOf[cell]] = true;
                    free.Enqueue(valueOf[cell]);
                }
            }
        }
        for (var i = 0; i < cells.Count; i++)
        {
            List<BigInteger>? kept = null;
            for (var j = 0; j < choices[i].Length; j++)
            {
                var value = choices[i][j];
                if (value == valueOf[i] || isFree[value] || component[i] == component[cells.Count + value])
                {
                    kept?.Add(values[value]);
                }
                else
                {
                    kept ??= [.. choices[i][..j].Select(number => values[number])];
                }
            }
            if (kept is not null && !net.Restrict(cells[i], IntegerSet.Of(kept)))
            {
                return false;
            }
        }
        return true;

        // Gives a variable a value, moving others on to another one where that makes room.
        bool TryPair(int cell, int round)
        {
            foreach (var value in choices[cell])
            {
                if (visited[value] != round)
                {
                    visited[value] = round;
                    if (ownerOf[value] < 0 || TryPair(ownerOf[value], round))
                    {
                        (valueOf[cell], ownerOf[value]) = (value, cell);
                        return true;
                    }
                }
            }
            return false;
        }
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => new Compound(isStrong ? "all_distinct" : "all_different", ListOf(arguments));

    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddAllDifferent(cells);
}

/// <summary>
/// The variables together are one of the rows of a table.
/// </summary>
internal sealed class TableRule(BigInteger[][] rows) : FdRule
{
    public override FdChange WakesOn => FdChange.Domain;

    public override bool IsCostly => rows.Length > 64;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var cells = link.Cells;
        var seen = new HashSet<BigInteger>[cells.Length];
        for (var i = 0; i < seen.Length; i++)
        {
            seen[i] = [];
        }
        var count = 0;
        foreach (var row in rows)
        {
            var isPossible = true;
            for (var i = 0; isPossible && i < cells.Length; i++)
            {
                isPossible = cells[i].Domain.Contains(row[i]) && (Array.IndexOf(cells, cells[i]) is var first && (first == i || row[first] == row[i]));
            }
            if (isPossible)
            {
                count++;
                for (var i = 0; i < cells.Length; i++)
                {
                    seen[i].Add(row[i]);
                }
            }
        }
        for (var i = 0; i < cells.Length; i++)
        {
            if (count == 0 || !net.Restrict(cells[i], IntegerSet.Of(seen[i])))
            {
                return false;
            }
        }
        // Of one column alone the domain says everything.
        return cells.Count(static cell => !cell.IsFixed) > 1 || net.Settle(link);
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
        => new Compound("tuples_in", Term.CreateList(ListOf(arguments)), Term.CreateList([.. rows.Select(static row => Term.CreateList([.. row.Select(static value => new Integer(value))]))]));

    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddTable(cells, rows);
}

/// <summary>
/// The second variable is the one of those after it that the first says, counting from 1.
/// </summary>
internal sealed class ElementRule : FdRule
{
    public override FdChange WakesOn => FdChange.Domain;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var (index, value) = (link.Cells[0], link.Cells[1]);
        var items = link.Cells.AsSpan(2);
        if (!net.AtLeast(index, 1) || !net.AtMost(index, items.Length))
        {
            return false;
        }
        var (places, all) = (new List<BigInteger>(), IntegerSet.Empty);
        foreach (var place in index.Domain.Values())
        {
            var item = items[(int)place - 1];
            if (!item.Domain.Intersect(value.Domain).IsEmpty)
            {
                places.Add(place);
                all = all.Union(item.Domain);
            }
        }
        if (places.Count == 0 || !net.Restrict(index, IntegerSet.Of(places)) || !net.Restrict(value, all))
        {
            return false;
        }
        if (!index.IsFixed)
        {
            return true;
        }
        var only = items[(int)index.Value - 1];
        return net.Restrict(only, value.Domain) && net.Restrict(value, only.Domain) && (!only.IsFixed || net.Settle(link));
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => new Compound("element", arguments[0], ListOf(arguments[2..]), arguments[1]);

    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddElement(cells[0], cells[1], cells[2..]);
}

/// <summary>
/// The first variable is how many of the others have a value.
/// </summary>
internal sealed class CountRule(BigInteger value) : FdRule
{
    public override FdChange WakesOn => FdChange.Domain;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var number = link.Cells[0];
        var items = link.Cells.AsSpan(1);
        var (have, could) = (0, 0);
        foreach (var item in items)
        {
            if (item.Domain.Contains(value))
            {
                could++;
                have += item.IsFixed ? 1 : 0;
            }
        }
        if (!net.AtLeast(number, have) || !net.AtMost(number, could))
        {
            return false;
        }
        if (have != could && (number.Domain.Max == have || number.Domain.Min == could))
        {
            // No other may have it, or every one that could must.
            var isEnough = number.Domain.Max == have;
            foreach (var item in items)
            {
                if (!item.IsFixed && !(isEnough ? net.Remove(item, value) : !item.Domain.Contains(value) || net.Fix(item, value)))
                {
                    return false;
                }
            }
            have = could;
        }
        return have != could || net.Settle(link);
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => new Compound("global_cardinality", ListOf(arguments[1..]), Term.CreateList(new Compound("-", new Integer(value), arguments[0])));

    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
    {
        var truths = new int[cells.Length - 1];
        for (var i = 1; i < cells.Length; i++)
        {
            truths[i - 1] = model.NewTruth();
            if (!model.AddTruthOfRange(cells[i], value, value, truths[i - 1]))
            {
                return false;
            }
        }
        return model.AddSum([.. truths.Select(static truth => (1L, truth)), (-1L, model.IndexOf(cells[0]))], FdRelation.Equal, 0, null);
    }
}

/// <summary>
/// Each variable says which place comes after its own, counting from 1, and following them leads once through every place and back.
/// </summary>
internal sealed class CircuitRule : FdRule
{
    public override FdChange WakesOn => FdChange.Value;

    // That no two places lead to the same one is a rule of its own.
    public override bool Propagate(FdNet net, FdLink link)
    {
        var cells = link.Cells;
        var isAfter = new bool[cells.Length];
        foreach (var cell in cells)
        {
            if (cell.IsFixed && cell.Value.Sign > 0 && cell.Value <= cells.Length)
            {
                isAfter[(int)cell.Value - 1] = true;
            }
        }
        for (var start = 0; start < cells.Length; start++)
        {
            // From the beginning of a chain to its end, which must not lead back unless every place is on it.
            if (isAfter[start])
            {
                continue;
            }
            var (end, length) = (start, 1);
            while (cells[end].IsFixed && length <= cells.Length)
            {
                (end, length) = ((int)cells[end].Value - 1, length + 1);
            }
            if (length < cells.Length && !net.Remove(cells[end], start + 1))
            {
                return false;
            }
        }

        // A round of places that all have a next one has no beginning.
        var (at, steps) = (0, 0);
        while (steps < cells.Length && cells[at].IsFixed)
        {
            (at, steps) = ((int)cells[at].Value - 1, steps + 1);
            if (at == 0)
            {
                break;
            }
        }
        if (at == 0 && steps > 0 && steps < cells.Length)
        {
            return false;
        }
        if (!Array.TrueForAll(cells, static cell => cell.IsFixed))
        {
            return !HasShortRound(cells);
        }
        return steps == cells.Length && net.Settle(link);
    }

    private static bool HasShortRound(FdCell[] cells)
    {
        var seen = new int[cells.Length];
        for (var start = 0; start < cells.Length; start++)
        {
            var at = start;
            while (seen[at] == 0 && cells[at].IsFixed)
            {
                seen[at] = start + 1;
                at = (int)cells[at].Value - 1;
            }
            if (cells[at].IsFixed && seen[at] == start + 1)
            {
                return true;
            }
        }
        return false;
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => new Compound("circuit", ListOf(arguments));

    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddCircuit(cells);
}

/// <summary>
/// No two tasks overlap. The variables are the starts, and then the durations. Rules for every two of them do the work, and this one is what it comes to:
/// how it is told of, and what a solver is given, which can do more with all of them together.
/// </summary>
internal sealed class NoOverlapRule : FdRule
{
    public override FdChange WakesOn => FdChange.Value;

    public override bool Propagate(FdNet net, FdLink link) => !Array.TrueForAll(link.Cells, static cell => cell.IsFixed) || net.Settle(link);

    public override Term? ToGoal(ReadOnlySpan<Term> arguments) => new Compound("serialized", ListOf(arguments[..(arguments.Length / 2)]), ListOf(arguments[(arguments.Length / 2)..]));

    public override bool Describe(FiniteDomainModel model, FdCell[] cells) => model.AddNoOverlap(cells[..(cells.Length / 2)], cells[(cells.Length / 2)..]);
}

/// <summary>
/// Tasks never use more of something together than there is. The variables are the starts, the durations, the ends, the uses, and then the limit.
/// </summary>
internal sealed class CapacityRule : FdRule
{
    public override bool IsCostly => true;

    public override bool Propagate(FdNet net, FdLink link)
    {
        var count = (link.Cells.Length - 1) / 4;
        var limit = link.Cells[^1];
        FdCell Start(int i) => link.Cells[i];
        FdCell Duration(int i) => link.Cells[count + i];
        FdCell End(int i) => link.Cells[(2 * count) + i];
        FdCell Use(int i) => link.Cells[(3 * count) + i];

        // Where a task must be going on whenever it starts: from its last start to its first end. The use there adds up to a profile that no task may be added to beyond the limit.
        var parts = new List<(int Task, BigInteger From, BigInteger To, BigInteger Use)>();
        for (var i = 0; i < count; i++)
        {
            if (Start(i).Domain.Max.IsFinite && End(i).Domain.Min.IsFinite && Start(i).Domain.Max < End(i).Domain.Min && Use(i).Domain.Min.Sign > 0)
            {
                parts.Add((i, Start(i).Domain.Max.Value, End(i).Domain.Min.Value, Use(i).Domain.Min.Value));
            }
        }
        var profile = new List<(BigInteger From, BigInteger To, BigInteger Use, HashSet<int> Tasks)>();
        BigInteger[] times = [.. parts.SelectMany(static part => new[] { part.From, part.To }).Distinct().Order()];
        for (var t = 0; t + 1 < times.Length; t++)
        {
            var here = parts.Where(part => part.From <= times[t] && part.To > times[t]).ToList();
            if (here.Count > 0)
            {
                var use = here.Aggregate(BigInteger.Zero, static (sum, part) => sum + part.Use);
                if (!net.AtLeast(limit, use))
                {
                    return false;
                }
                profile.Add((times[t], times[t + 1], use, [.. here.Select(static part => part.Task)]));
            }
        }
        for (var i = 0; i < count; i++)
        {
            var (duration, own) = (Duration(i).Domain.Min, Use(i).Domain.Min);
            if (duration.Sign <= 0 || own.Sign <= 0 || (Start(i).IsFixed && End(i).IsFixed))
            {
                continue;
            }

            // It cannot be going on where there is not enough left for it, so its start moves past there, and its end before.
            foreach (var (from, to, use, tasks) in profile)
            {
                if (!tasks.Contains(i) && limit.Domain.Max < own + use && Start(i).Domain.Min < to && Start(i).Domain.Min + duration > from && !net.AtLeast(Start(i), to))
                {
                    return false;
                }
            }
            foreach (var (from, to, use, tasks) in Enumerable.Reverse(profile))
            {
                if (!tasks.Contains(i) && limit.Domain.Max < own + use && End(i).Domain.Max > from && End(i).Domain.Max - duration < to && !net.AtMost(End(i), from))
                {
                    return false;
                }
            }
        }
        return !Array.TrueForAll(link.Cells, static cell => cell.IsFixed) || net.Settle(link);
    }

    public override Term? ToGoal(ReadOnlySpan<Term> arguments)
    {
        var count = (arguments.Length - 1) / 4;
        var tasks = new Term[count];
        for (var i = 0; i < count; i++)
        {
            tasks[i] = new Compound("task", arguments[i], arguments[count + i], arguments[(2 * count) + i], arguments[(3 * count) + i], new Var("_"));
        }
        return new Compound("cumulative", Term.CreateList(tasks), Term.CreateList(new Compound("limit", arguments[^1])));
    }

    public override bool Describe(FiniteDomainModel model, FdCell[] cells)
    {
        var count = (cells.Length - 1) / 4;
        return model.AddCapacity(cells[..count], cells[count..(2 * count)], cells[(2 * count)..(3 * count)], cells[(3 * count)..(4 * count)], cells[^1]);
    }
}
