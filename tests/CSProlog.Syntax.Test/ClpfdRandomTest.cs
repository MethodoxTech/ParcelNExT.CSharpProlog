using System.Globalization;
using System.Numerics;

namespace CSProlog.Syntax.Test;

// Random small problems, whose answers have to be those that going through every assignment one by one gives, in the same order.
public class ClpfdRandomTest
{
    private const int Low = -3;
    private const int High = 4;

    // An expression, or a constraint, as text and as what it is worth for an assignment. No value stands for none, as of a division by 0.
    private sealed record Expression(string Text, Func<int[], BigInteger?> Value);

    private sealed record Constraint(string Text, Func<int[], bool> Holds);

    private static string Name(int i) => ((char)('A' + i)).ToString(CultureInfo.InvariantCulture);

    private static Expression RandomExpression(Random random, int variables, int depth)
    {
        if (depth == 0 || random.Next(4) == 0)
        {
            if (random.Next(3) == 0)
            {
                var number = random.Next(-4, 6);
                return new(number < 0 ? $"({number})" : $"{number}", _ => number);
            }
            var variable = random.Next(variables);
            return new(Name(variable), values => values[variable]);
        }
        var x = RandomExpression(random, variables, depth - 1);
        if (random.Next(6) == 0)
        {
            return random.Next(3) switch
            {
                0 => new($"abs({x.Text})", values => x.Value(values) is { } a ? BigInteger.Abs(a) : null),
                1 => new($"(- {x.Text})", values => -x.Value(values)),
                _ => new($"(\\ {x.Text})", values => x.Value(values) is { } a ? -a - 1 : null),
            };
        }
        var y = RandomExpression(random, variables, depth - 1);
        var (name, isInfix, apply) = ((string, bool, Func<BigInteger, BigInteger, BigInteger?>))(random.Next(14) switch
        {
            0 or 1 or 2 => ("+", true, static (a, b) => a + b),
            3 or 4 => ("-", true, static (a, b) => a - b),
            5 or 6 => ("*", true, static (a, b) => a * b),
            7 => ("//", true, static (a, b) => b.IsZero ? null : BigInteger.Divide(a, b)),
            8 => ("div", true, static (a, b) => b.IsZero ? null : BigInteger.Divide(a - (((a % b) + b) % b), b)),
            9 => ("mod", true, static (a, b) => b.IsZero ? null : ((a % b) + b) % b),
            10 => ("rem", true, static (a, b) => b.IsZero ? null : a % b),
            11 => ("max", false, static (a, b) => BigInteger.Max(a, b)),
            12 => ("min", false, static (a, b) => BigInteger.Min(a, b)),
            _ => ((string)"xor", true, static (a, b) => a ^ b),
        });
        return new(isInfix ? $"({x.Text} {name} {y.Text})" : $"{name}({x.Text}, {y.Text})", values => x.Value(values) is { } a && y.Value(values) is { } b ? apply(a, b) : null);
    }

    private static Constraint RandomComparison(Random random, int variables, int depth)
    {
        var (x, y) = (RandomExpression(random, variables, depth), RandomExpression(random, variables, random.Next(depth + 1)));
        var (name, test) = ((string, Func<int, bool>))(random.Next(6) switch
        {
            0 or 1 => ("#=", static order => order == 0),
            2 => ("#\\=", static order => order != 0),
            3 => ("#<", static order => order < 0),
            4 => ("#>=", static order => order >= 0),
            _ => ("#=<", static order => order <= 0),
        });
        return new($"{x.Text} {name} {y.Text}", values => x.Value(values) is { } a && y.Value(values) is { } b && test(a.CompareTo(b)));
    }

    private static Constraint RandomConstraint(Random random, int variables, int depth)
    {
        if (depth == 0 || random.Next(3) == 0)
        {
            if (random.Next(5) == 0)
            {
                var (variable, low, high) = (random.Next(variables), random.Next(Low, 1), random.Next(1, High + 1));
                return new($"{Name(variable)} in {low}..{high - 1}\\/{high + 1}", values => (values[variable] >= low && values[variable] < high) || values[variable] == high + 1);
            }
            return RandomComparison(random, variables, 1);
        }
        var p = RandomConstraint(random, variables, depth - 1);
        if (random.Next(5) == 0)
        {
            return new($"#\\ ({p.Text})", values => !p.Holds(values));
        }
        var q = RandomConstraint(random, variables, depth - 1);
        var (name, apply) = ((string, Func<bool, bool, bool>))(random.Next(6) switch
        {
            0 => ("#/\\", static (a, b) => a && b),
            1 => ("#\\/", static (a, b) => a || b),
            2 => ("#\\", static (a, b) => a != b),
            3 => ("#==>", static (a, b) => !a || b),
            4 => ("#<==", static (a, b) => a || !b),
            _ => ("#<==>", static (a, b) => a == b),
        });
        return new($"({p.Text}) {name} ({q.Text})", values => apply(p.Holds(values), q.Holds(values)));
    }

    private static Constraint RandomGlobal(Random random, int variables)
    {
        int[] Numbers(int count, int low, int high) => [.. Enumerable.Range(0, count).Select(_ => random.Next(low, high + 1))];
        int[] all = [.. Enumerable.Range(0, variables)];
        random.Shuffle(all);
        var some = all[..random.Next(2, variables + 1)];
        static string List(IEnumerable<int> variables) => $"[{string.Join(", ", variables.Select(Name))}]";
        static string Row(IEnumerable<int> numbers) => $"[{string.Join(", ", numbers)}]";
        switch (random.Next(11))
        {
            case 0:
                return new($"all_different({List(some)})", values => some.Select(i => values[i]).Distinct().Count() == some.Length);
            case 1:
                return new($"all_distinct({List(some)})", values => some.Select(i => values[i]).Distinct().Count() == some.Length);
            case 2:
                var factors = Numbers(some.Length, -2, 3);
                var limit = random.Next(-3, 7);
                return new($"scalar_product({Row(factors)}, {List(some)}, #=<, {limit})", values => some.Select((v, i) => factors[i] * values[v]).Sum() <= limit);
            case 3:
                return new($"sum({List(some)}, #=, {Name(all[^1])} + 1)", values => some.Sum(i => values[i]) == values[all[^1]] + 1);
            case 4:
                var rows = Enumerable.Range(0, random.Next(3, 30)).Select(_ => Numbers(some.Length, Low, High)).ToArray();
                return new($"tuples_in([{List(some)}], {$"[{string.Join(", ", rows.Select(Row))}]"})", values => Array.Exists(rows, row => row.Select((value, i) => value == values[some[i]]).All(static same => same)));
            case 5:
                return new($"element({Name(all[0])}, {List(some)}, {Name(all[^1])})", values => values[all[0]] >= 1 && values[all[0]] <= some.Length && values[some[values[all[0]] - 1]] == values[all[^1]]);
            case 6:
                var (count, wanted) = (random.Next(variables), random.Next(Low, High));
                return new($"(global_cardinality({List(some)}, [{wanted}-{Name(count)}, {wanted + 1}-_, {wanted + 2}-_]))",
                    values => some.All(i => values[i] >= wanted && values[i] <= wanted + 2) && some.Count(i => values[i] == wanted) == values[count]);
            case 7:
                var durations = Numbers(some.Length, 0, 3);
                return new($"serialized({List(some)}, {Row(durations)})",
                    values => some.Select((v, i) => (Start: values[v], End: values[v] + durations[i])).ToArray() is var tasks && tasks.Index().All(a => tasks.Index().All(b => a.Index == b.Index || a.Item.End <= b.Item.Start || b.Item.End <= a.Item.Start)));
            case 8:
                var (lengths, uses, most) = (Numbers(some.Length, 1, 3), Numbers(some.Length, 0, 3), random.Next(2, 5));
                return new($"cumulative([{string.Join(", ", some.Select((v, i) => $"task({Name(v)}, {lengths[i]}, _, {uses[i]}, _)"))}], [limit({most})])",
                    values => Enumerable.Range(Low, High - Low + 4).All(time => some.Select((v, i) => values[v] <= time && time < values[v] + lengths[i] ? uses[i] : 0).Sum() <= most));
            case 9:
                return new($"circuit({List(all)})", values =>
                {
                    var (at, seen) = (0, new HashSet<int>());
                    while (values[all[at]] is >= 1 and var next && next <= all.Length && seen.Add(next))
                    {
                        at = next - 1;
                    }
                    return seen.Count == all.Length && at == 0;
                });
            default:
                var half = variables / 2;
                return new($"lex_chain([{List(all[..half])}, {List(all[half..(2 * half)])}])", values =>
                {
                    for (var i = 0; i < half; i++)
                    {
                        if (values[all[i]] != values[all[half + i]])
                        {
                            return values[all[i]] < values[all[half + i]];
                        }
                    }
                    return true;
                });
        }
    }

    private static void Check(int seed, Func<Random, int, Constraint> make, int variables, int constraints)
    {
        var random = new Random(seed);
        var all = Enumerable.Range(0, constraints).Select(_ => make(random, variables)).ToArray();
        var names = string.Join(", ", Enumerable.Range(0, variables).Select(Name));

        // Before the domains are known, after, or in between.
        var goals = all.Select(static constraint => constraint.Text).ToList();
        goals.Insert(random.Next(goals.Count + 1), $"[{names}] ins {Low}..{High}");
        var isDown = random.Next(4) == 0;
        var branching = random.Next(3) switch { 0 => "step", 1 => "enum", _ => "bisect" };
        var query = string.Join(", ", goals) + $", findall([{names}], labeling([{(isDown ? "down" : "up")}, {branching}], [{names}]), All)";

        var expected = EveryAnswer(all, variables, isDown);
        Assert.That(Ask(new PrologEngine(), query), Is.EqualTo(Text(expected)), $"{seed}: {query}");
    }

    // Every assignment for which all of some constraints hold, in order.
    private static List<int[]> EveryAnswer(Constraint[] all, int variables, bool isDown)
    {
        var answers = new List<int[]>();
        for (var n = 0; n < Math.Pow(High - Low + 1, variables); n++)
        {
            var values = new int[variables];
            var rest = n;
            for (var i = variables - 1; i >= 0; i--)
            {
                values[i] = isDown ? High - (rest % (High - Low + 1)) : Low + (rest % (High - Low + 1));
                rest /= High - Low + 1;
            }
            if (Array.TrueForAll(all, constraint => constraint.Holds(values)))
            {
                answers.Add(values);
            }
        }
        return answers;
    }

    private static string Text(IEnumerable<int[]> answers) => $"[{string.Join(",", answers.Select(static values => $"[{string.Join(",", values)}]"))}]";

    private static string Ask(PrologEngine engine, string query)
    {
        engine.Consult(":- use_module(library(clpfd)).");
        return engine.Solve(query).FirstOrDefault() is { } solution ? engine.FormatTerm(solution["All"]) : "[]";
    }

    // With another search beside that of the engine, which here has all the answers beforehand but tells them only now and then. Gives how many it told.
    private static int CheckTurns(int seed)
    {
        const int Variables = 3;
        var random = new Random(seed);
        var all = Enumerable.Range(0, 1 + (seed % 2)).Select(_ => random.Next(2) == 0 ? RandomGlobal(random, Variables) : RandomComparison(random, Variables, 1)).ToArray();
        var (isDown, isInOrder, hasGoal) = (random.Next(4) == 0, random.Next(3) > 0, random.Next(3) == 0);
        int[] factors = [.. Enumerable.Range(0, Variables).Select(_ => random.Next(-2, 3))];

        // What is to be small, or nothing much, is a variable like the others, and the last one.
        int Worth(int[] values) => hasGoal ? values.Select((value, i) => value * factors[i]).Sum() : 0;
        var answers = EveryAnswer(all, Variables, isDown).Select(values => (int[])[.. values, Worth(values)]).OrderBy(static values => values[^1]).ToList();
        var names = string.Join(", ", Enumerable.Range(0, Variables + 1).Select(Name));
        var last = Name(Variables);
        var worth = hasGoal ? string.Join(" + ", factors.Select(static (factor, i) => $"({factor}) * {Name(i)}")) : "0";
        var query = $"[{names[..^3]}] ins {Low}..{High}, {last} #= {worth}, {string.Join(", ", all.Select(static constraint => constraint.Text))}, "
            + $"findall([{names}], labeling([{(hasGoal ? $"min({last}), " : string.Empty)}{(isDown ? "down" : "up")}, {(isInOrder ? "leftmost" : "ff")}], [{names[..^3]}{(hasGoal ? $", {last}" : string.Empty)}]), All)";

        var told = 0;
        IEnumerable<long[]?> Search(FiniteDomainModel model)
        {
            long[] Tell(int[] values)
            {
                told++;
                var answer = new long[model.Domains.Count];
                for (var i = 0; i < model.Choices.Count; i++)
                {
                    answer[model.Choices[i].Variable] = values[i];
                }
                return answer;
            }

            var given = model.Given.Select(static values => string.Join(',', values)).ToHashSet();
            bool IsGiven(int[] values) => given.Contains(string.Join(',', values.Take(model.Choices.Count)));
            var open = answers.Where(values => model.Choices.Index().All(choice => model.Domains[choice.Item.Variable].Any(range => range.Low <= values[choice.Index] && values[choice.Index] <= range.High))).ToArray();
            if (model.Goal is not null)
            {
                open = [.. open.Take(1)];
            }
            else if (model.IsInOrder)
            {
                open = open[(Array.FindIndex(open, IsGiven) + 1)..];
            }
            else
            {
                open = [.. open.Where(values => !IsGiven(values))];
                random.Shuffle(open);
            }
            foreach (var values in open)
            {
                for (var i = random.Next(3); i > 0; i--)
                {
                    yield return null;
                }
                yield return Tell(values);
            }
        }

        var engine = new PrologEngine();

        // A variable that has its value from the start is not among the choices, and there is no telling here which it was.
        engine.SetFiniteDomainSearch((model, _) => model.Choices.Count == Variables + (hasGoal ? 1 : 0) ? Search(model) : null, random.Next(4));
        var actual = Ask(engine, query);
        if (isInOrder)
        {
            Assert.That(actual, Is.EqualTo(Text(answers)), $"{seed}: {query}");
        }
        else
        {
            static IEnumerable<string> Sorted(string text) => text.Trim('[', ']').Split("],[").Order(StringComparer.Ordinal);
            Assert.That(Sorted(actual), Is.EqualTo(Sorted(Text(answers))), $"{seed}: {query}");
        }
        return told;
    }

    [Test]
    public void Comparisons([Range(0, 9)] int part)
    {
        for (var seed = part * 100; seed < (part + 1) * 100; seed++)
        {
            Check(seed, static (random, variables) => RandomComparison(random, variables, 2), 3, 1 + (seed % 3));
        }
    }

    [Test]
    public void Connectives([Range(0, 9)] int part)
    {
        for (var seed = part * 100; seed < (part + 1) * 100; seed++)
        {
            Check(seed, static (random, variables) => RandomConstraint(random, variables, 2), 3, 1 + (seed % 3));
        }
    }

    [Test]
    public void Globals([Range(0, 9)] int part)
    {
        for (var seed = part * 60; seed < (part + 1) * 60; seed++)
        {
            Check(seed, RandomGlobal, 4, 1 + (seed % 3));
        }
    }

    [Test]
    public void Turns([Range(0, 9)] int part)
    {
        var told = 0;
        for (var seed = part * 100; seed < (part + 1) * 100; seed++)
        {
            told += CheckTurns(seed);
        }

        // Or this would have tested nothing.
        Assert.That(told, Is.GreaterThan(100));
    }
}
