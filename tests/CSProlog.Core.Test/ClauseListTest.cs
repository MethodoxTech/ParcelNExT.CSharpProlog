using System.Collections.Immutable;

namespace CSProlog.Test;

// The clause store against a plain immutable list, which is what it has to behave as.
public class ClauseListTest
{
    private static Term Argument(Random random) => random.Next(12) switch
    {
        < 4 => new Atom("a" + random.Next(6)),
        < 7 => new Integer(random.Next(6)),
        7 => new Compound("f", new Integer(random.Next(3))),
        8 => new Compound("f", new Integer(1), new Integer(2)),
        9 => new Float(random.Next(3)),
        10 => new PrologString("a" + random.Next(3)),
        _ => new Var("V"),
    };

    private static bool CanMatch(Term head, Term goal) => (head, goal) switch
    {
        (Var, _) or (_, Var) => true,
        (Compound x, Compound y) => x.Name == y.Name && x.Arguments.Count == y.Arguments.Count,
        _ => head.Equals(goal),
    };

    // Clauses come and go at both ends and in the middle, while earlier calls are still going through theirs.
    [Test]
    public void AFewThousandChanges_GiveWhatAPlainListGives([Range(1, 40)] int seed)
    {
        var random = new Random(seed);
        var store = new ClauseList();
        var model = ImmutableList<Clause>.Empty;
        var running = new List<(IEnumerator<Clause> Actual, Queue<Clause> Expected, Compound Goal)>();
        var variableShare = random.Next(3);
        for (var step = 0; step < 3000; step++)
        {
            switch (random.Next(10))
            {
                case < 4:
                    var first = variableShare == 0 && random.Next(4) > 0 ? new Integer(random.Next(400)) : Argument(random);
                    var clause = new Clause(new Compound("p", first, Argument(random)), new Atom("true"));
                    var atEnd = random.Next(3) > 0;
                    store.Add(clause, atEnd);
                    model = atEnd ? model.Add(clause) : model.Insert(0, clause);
                    break;
                case < 7 when model.Count > random.Next(60):
                    var victim = random.Next(3) switch
                    {
                        0 => model[0],
                        1 => model[^1],
                        _ => model[random.Next(model.Count)],
                    };
                    store.Remove(victim).Is(true);
                    store.Remove(victim).Is(false);
                    model = model.Remove(victim, ReferenceEqualityComparer.Instance);
                    break;
                case 7:
                    // A call: what it will see is fixed now.
                    var goal = new Compound("p", Argument(random), Argument(random));
                    var expected = model.Where(c => Enumerable.Range(0, 2).All(i => CanMatch(((Compound)c.Head).Arguments[i], goal.Arguments[i])));
                    running.Add((store.Candidates(goal).All().GetEnumerator(), new(expected), goal));
                    break;
                default:
                    if (running.Count > 0)
                    {
                        var which = random.Next(running.Count);
                        if (!Advance(running[which], random.Next(20)))
                        {
                            running.RemoveAt(which);
                        }
                    }
                    break;
            }
            store.Count.Is(model.Count);
        }
        store.ToArray().Is(model);
        foreach (var call in running)
        {
            while (Advance(call, 1))
            {
            }
        }

        // An index may give clauses that cannot match, but it has to give all that can, in order.
        static bool Advance((IEnumerator<Clause> Actual, Queue<Clause> Expected, Compound Goal) call, int count)
        {
            for (var i = 0; i < count; i++)
            {
                Clause? next = null;
                while (next is null && call.Actual.MoveNext())
                {
                    var head = (Compound)call.Actual.Current.Head;
                    next = Enumerable.Range(0, 2).All(i => CanMatch(head.Arguments[i], call.Goal.Arguments[i])) ? call.Actual.Current : null;
                }
                if (next is null)
                {
                    call.Expected.Count.Is(0);
                    return false;
                }
                ReferenceEquals(call.Expected.Dequeue(), next).Is(true);
            }
            return true;
        }
    }

    // Without indexes on both arguments this looks through a million clauses for each of the calls.
    [Test]
    public void AnIndex_LeavesFewClausesToLookThrough()
    {
        var store = new ClauseList(Enumerable.Range(0, 20000).Select(i => new Clause(new Compound("p", new Integer(i), new Atom("k" + (i * 7 % 20000))), new Atom("true"))));
        store.Candidates(new Compound("p", new Integer(5), new Var("X"))).Length.Is(1);
        store.Candidates(new Compound("p", new Var("X"), new Atom("k14"))).Length.Is(1);
        store.Candidates(new Compound("p", new Atom("none"), new Var("X"))).Length.Is(0);
        store.Candidates(new Compound("p", new Var("X"), new Var("Y"))).Length.Is(20000);
        store.Add(new Clause(new Compound("p", new Integer(5), new Atom("again")), new Atom("true")), atEnd: true);
        store.Candidates(new Compound("p", new Integer(5), new Var("X"))).Length.Is(2);
    }

    // A queue and a stack stay quick however long they are used: the places of removed clauses are given up.
    [Test]
    public void AQueueAndAStack_DoNotGrow()
    {
        var queue = new ClauseList();
        var stack = new ClauseList();
        for (var i = 0; i < 100000; i++)
        {
            var (last, first) = (new Clause(new Compound("q", new Integer(i)), new Atom("true")), new Clause(new Compound("s", new Integer(i)), new Atom("true")));
            queue.Add(last, atEnd: true);
            stack.Add(first, atEnd: false);
            if (i >= 10)
            {
                queue.Remove(queue.Candidates(null).All().First());
                stack.Remove(stack.Candidates(null).All().First());
            }
        }
        queue.Count.Is(10);
        stack.Count.Is(10);
        queue.Candidates(null).Length.Is(length => length < 100);
        stack.Candidates(null).Length.Is(length => length < 100);
    }
}
