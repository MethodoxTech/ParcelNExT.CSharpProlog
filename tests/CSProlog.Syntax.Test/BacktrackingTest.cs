using System.Text;

namespace CSProlog.Syntax.Test;

// The trail leaves out what backtracking cannot need. Leaving out too much gives a wrong answer without any error, so random programs are run by the
// engine and by a small interpreter that copies everything at every choice, and have to give the same answers in the same order.
public class BacktrackingTest
{
    [Test]
    public void RandomPrograms_GiveTheAnswersThatCopyingGives([Range(1, 60)] int seed)
    {
        var random = new Random(seed);
        for (var i = 0; i < 25; i++)
        {
            var program = RandomProgram(random);
            var query = RandomBody(random, 3, 4, 0);
            var engine = new PrologEngine { OccursCheck = true };
            engine.Consult(program);
            var expected = new CopyingInterpreter(engine, program).Solve(query).Take(200).ToList();
            var actual = engine.Solve($"{query}, T = [A, B, C].").Take(200).Select(s => Normal(engine.FormatTerm(s["T"]))).ToList();
            Assert.That(actual, Is.EqualTo(expected), $"{program}\n?- {query}.");
        }
    }

    // Predicates p0 to p5, each of which calls only later ones, so every program ends.
    private static string RandomProgram(Random random)
    {
        var program = new StringBuilder();
        for (var p = 0; p < 6; p++)
        {
            for (var c = random.Next(1, 4); c > 0; c--)
            {
                program.AppendLine($"p{p}({RandomTerm(random, 2)}, {RandomTerm(random, 2)}){(p < 5 && random.Next(3) > 0 ? " :- " + RandomBody(random, 2, 3, p + 1) : "")}.");
            }
        }
        return program.ToString();
    }

    private static string RandomBody(Random random, int depth, int length, int from)
        => string.Join(", ", Enumerable.Range(0, random.Next(1, length + 1)).Select(_ => RandomGoal(random, depth, from)));

    private static string RandomGoal(Random random, int depth, int from) => random.Next(depth > 0 ? 18 : 9) switch
    {
        < 5 when from < 6 => $"p{random.Next(from, 6)}({RandomTerm(random, 1)}, {RandomTerm(random, 1)})",
        5 => $"{Variable(random)} == {RandomTerm(random, 1)}",
        6 => $"member({Variable(random)}, [{RandomTerm(random, 1)}, {RandomTerm(random, 1)}])",
        7 => $"append({Variable(random)}, {Variable(random)}, [{RandomTerm(random, 1)}, a])",
        < 9 => $"{RandomTerm(random, 1)} = {RandomTerm(random, 2)}",
        9 or 10 => $"({RandomBody(random, depth - 1, 2, from)} ; {RandomBody(random, depth - 1, 2, from)})",
        11 or 12 => $"({RandomBody(random, depth - 1, 2, from)} -> {RandomBody(random, depth - 1, 2, from)} ; {RandomBody(random, depth - 1, 2, from)})",
        13 => $"({RandomBody(random, depth - 1, 2, from)} *-> {RandomBody(random, depth - 1, 2, from)} ; {RandomBody(random, depth - 1, 2, from)})",
        14 => $"\\+ ({RandomBody(random, depth - 1, 2, from)})",
        15 => $"once(({RandomBody(random, depth - 1, 2, from)}))",
        // D stands for nothing but the list, since a bag that is something else is an error.
        16 => $"findall({RandomTerm(random, 1)}, ({RandomBody(random, depth - 1, 2, from)}), D), {Variable(random)} = D",
        _ => "!",
    };

    private static string RandomTerm(Random random, int depth) => random.Next(depth > 0 ? 9 : 6) switch
    {
        < 3 => Variable(random),
        3 => "a",
        4 => "b",
        5 => "1",
        6 => $"[{RandomTerm(random, depth - 1)}|{Variable(random)}]",
        _ => $"f({RandomTerm(random, depth - 1)}, {RandomTerm(random, depth - 1)})",
    };

    private static string Variable(Random random) => ((char)('A' + random.Next(3))).ToString();

    // Names variables by their first appearance, since the two interpreters name them differently.
    private static string Normal(string term)
    {
        var names = new Dictionary<string, string>();
        return System.Text.RegularExpressions.Regex.Replace(term, "_G[0-9]+|\\b[A-Z][A-Za-z0-9_]*|_[0-9]+", match =>
        {
            if (!names.TryGetValue(match.Value, out var name))
            {
                names[match.Value] = name = "V" + names.Count;
            }
            return name;
        });
    }

    // Prolog as its definition has it: a state is a persistent map of bindings, so going back is using the old map.
    private sealed class CopyingInterpreter(PrologEngine engine, string program)
    {
        private sealed class Stop(int depth) : Exception
        {
            public int Depth { get; } = depth;
        }

        private readonly List<(Term Head, Term Body)> clauses = Read(program);
        private int depth;

        private static List<(Term Head, Term Body)> Read(string program)
        {
            var reader = new PrologReader(program, new SyntaxState());
            var clauses = new List<(Term, Term)>();
            while (reader.ReadClause() is { } clause)
            {
                clauses.Add(clause is Compound { Name: ":-" } rule ? (rule.Arguments[0], rule.Arguments[1]) : (clause, new Atom("true")));
            }
            return clauses;
        }

        public IEnumerable<string> Solve(string query)
        {
            var read = new PrologReader($"q([A, B, C]) :- {query}.", new SyntaxState()).ReadClause()!;
            var rule = (Compound)read;
            var answer = ((Compound)rule.Arguments[0]).Arguments[0];
            var empty = System.Collections.Immutable.ImmutableDictionary.Create<Var, Term>(ReferenceEqualityComparer.Instance);
            foreach (var state in this.Body(rule.Arguments[1], empty))
            {
                yield return Normal(engine.FormatTerm(Deep(answer, state)));
            }
        }

        // The answers of a body, with a cut that stays inside of it.
        private IEnumerable<System.Collections.Immutable.ImmutableDictionary<Var, Term>> Body(Term body, System.Collections.Immutable.ImmutableDictionary<Var, Term> state)
        {
            var barrier = ++this.depth;
            using var answers = this.Goal(body, state, barrier).GetEnumerator();
            while (true)
            {
                try
                {
                    if (!answers.MoveNext())
                    {
                        yield break;
                    }
                }
                catch (Stop stop) when (stop.Depth == barrier)
                {
                    yield break;
                }
                yield return answers.Current;
            }
        }

        private IEnumerable<System.Collections.Immutable.ImmutableDictionary<Var, Term>> Goal(Term goal, System.Collections.Immutable.ImmutableDictionary<Var, Term> state, int barrier)
        {
            switch (Shallow(goal, state))
            {
                case Atom { Name: "!" }:
                    yield return state;
                    throw new Stop(barrier);
                case Atom { Name: "true" }:
                    yield return state;
                    break;
                case Compound { Name: "," } both:
                    foreach (var first in this.Goal(both.Arguments[0], state, barrier))
                    {
                        foreach (var second in this.Goal(both.Arguments[1], first, barrier))
                        {
                            yield return second;
                        }
                    }
                    break;
                case Compound { Name: ";", Arguments: [Compound { Name: "->" or "*->" } condition, var otherwise] }:
                    var holds = false;
                    foreach (var first in this.Body(condition.Arguments[0], state))
                    {
                        holds = true;
                        foreach (var second in this.Goal(condition.Arguments[1], first, barrier))
                        {
                            yield return second;
                        }
                        if (condition.Name == "->")
                        {
                            break;
                        }
                    }
                    if (!holds)
                    {
                        foreach (var second in this.Goal(otherwise, state, barrier))
                        {
                            yield return second;
                        }
                    }
                    break;
                case Compound { Name: ";" } either:
                    foreach (var answer in this.Goal(either.Arguments[0], state, barrier).Concat(this.Goal(either.Arguments[1], state, barrier)))
                    {
                        yield return answer;
                    }
                    break;
                case Compound { Name: "\\+" } not:
                    if (!this.Body(not.Arguments[0], state).Any())
                    {
                        yield return state;
                    }
                    break;
                case Compound { Name: "once" } once:
                    foreach (var answer in this.Body(once.Arguments[0], state).Take(1))
                    {
                        yield return answer;
                    }
                    break;
                case Compound { Name: "findall" } all:
                    var found = this.Body(all.Arguments[1], state).Select(answer => Fresh(Deep(all.Arguments[0], answer))).ToArray();
                    if (Unify(all.Arguments[2], Term.CreateList(found), state) is { } bound)
                    {
                        yield return bound;
                    }
                    break;
                case Compound { Name: "=" } equal:
                    if (Unify(equal.Arguments[0], equal.Arguments[1], state) is { } unified)
                    {
                        yield return unified;
                    }
                    break;
                case Compound { Name: "==" } same:
                    if (Deep(same.Arguments[0], state).Equals(Deep(same.Arguments[1], state)))
                    {
                        yield return state;
                    }
                    break;
                case Compound { Name: "member" } member:
                    foreach (var item in Items(member.Arguments[1], state))
                    {
                        if (Unify(member.Arguments[0], item, state) is { } chosen)
                        {
                            yield return chosen;
                        }
                    }
                    break;
                case Compound { Name: "append" } append:
                    var whole = Items(append.Arguments[2], state);
                    for (var i = 0; i <= whole.Count; i++)
                    {
                        if (Unify(append.Arguments[0], Term.CreateList([.. whole.Take(i)]), state) is { } left && Unify(append.Arguments[1], Term.CreateList([.. whole.Skip(i)]), left) is { } split)
                        {
                            yield return split;
                        }
                    }
                    break;
                case Compound call:
                    var cut = ++this.depth;
                    foreach (var (head, body) in this.clauses)
                    {
                        var renamed = (Compound)Fresh(new Compound("c", head, body));
                        if (((Compound)head).Name != call.Name || Unify(call, renamed.Arguments[0], state) is not { } entered)
                        {
                            continue;
                        }
                        using var answers = this.Goal(renamed.Arguments[1], entered, cut).GetEnumerator();
                        var isCut = false;
                        while (true)
                        {
                            try
                            {
                                if (!answers.MoveNext())
                                {
                                    break;
                                }
                            }
                            catch (Stop stop) when (stop.Depth == cut)
                            {
                                isCut = true;
                                break;
                            }
                            yield return answers.Current;
                        }
                        if (isCut)
                        {
                            break;
                        }
                    }
                    break;
            }
        }

        private static List<Term> Items(Term list, System.Collections.Immutable.ImmutableDictionary<Var, Term> state)
        {
            var items = new List<Term>();
            for (var rest = Shallow(list, state); rest is Compound { Name: ".", Arguments: [var item, var next] }; rest = Shallow(next, state))
            {
                items.Add(item);
            }
            return items;
        }

        private static Term Shallow(Term term, System.Collections.Immutable.ImmutableDictionary<Var, Term> state)
        {
            while (term is Var variable && state.TryGetValue(variable, out var value))
            {
                term = value;
            }
            return term;
        }

        private static Term Deep(Term term, System.Collections.Immutable.ImmutableDictionary<Var, Term> state)
            => Shallow(term, state) is var known && known is Compound compound ? new Compound(compound.Name, [.. compound.Arguments.Select(argument => Deep(argument, state))]) : known;

        private static Term Fresh(Term term)
        {
            var names = new Dictionary<Var, Var>(ReferenceEqualityComparer.Instance);
            Term Copy(Term part) => part switch
            {
                Var variable => names.TryGetValue(variable, out var known) ? known : names[variable] = new Var("_"),
                Compound compound => new Compound(compound.Name, [.. compound.Arguments.Select(Copy)]),
                _ => part,
            };
            return Copy(term);
        }

        // With the occurs check, so that a cyclic term does not come up, which this could not follow. The engine is asked the same way.
        private static System.Collections.Immutable.ImmutableDictionary<Var, Term>? Unify(Term left, Term right, System.Collections.Immutable.ImmutableDictionary<Var, Term>? state)
        {
            if (state is null)
            {
                return null;
            }
            var (a, b) = (Shallow(left, state), Shallow(right, state));
            if (ReferenceEquals(a, b))
            {
                return state;
            }
            if (a is Var || b is Var)
            {
                var (variable, value) = a is Var own ? (own, b) : ((Var)b, a);
                return Contains(Deep(value, state), variable) ? null : state.Add(variable, value);
            }
            if (a is Compound x && b is Compound y)
            {
                if (x.Name != y.Name || x.Arguments.Count != y.Arguments.Count)
                {
                    return null;
                }
                for (var i = 0; i < x.Arguments.Count; i++)
                {
                    state = Unify(x.Arguments[i], y.Arguments[i], state);
                }
                return state;
            }
            return a.Equals(b) ? state : null;
        }

        private static bool Contains(Term term, Var variable) => ReferenceEquals(term, variable) || (term is Compound compound && compound.Arguments.Any(argument => Contains(argument, variable)));
    }
}
