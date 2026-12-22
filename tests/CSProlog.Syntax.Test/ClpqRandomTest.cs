using System.Numerics;

namespace CSProlog.Syntax.Test;

// Random systems of linear constraints, whose answers have to be those that leaving out one variable after another gives, as Fourier and Motzkin did.
// That is far too slow for more than a few variables, and has nothing in common with how the library works.
public class ClpqRandomTest
{
    private const string Program = """
        :- use_module(library(clpq)).
        % The points of a grid that keep what an answer says of some variables.
        kept(Vars, Grid, Points) :-
            term_variables(Vars, Free), dump(Free, Copies, Cs), copy_term_nat(Free-Vars, Copies-Point),
            same_length(Point, Values),
            findall(Values, ( maplist([V]>>member(V, Grid), Values), copy_term_nat(Point-Cs, Values-Own), maplist(holds, Own) ), Points).
        holds(X = Y) :- !, X =:= Y.
        holds(C) :- call(C).
        """;

    // The sum of factors[i] * variable i and the last factor compares with 0.
    private sealed record Row(BigInteger[] Factors, string Relation)
    {
        public string Text(string[] names) => $"{string.Join(" + ", names.Select((name, i) => $"({this.Factors[i]}) * {name}"))} {this.Relation} {-this.Factors[^1]}";
    }

    private static Row RandomRow(Random random, int variables, string[] relations)
        => new([.. Enumerable.Range(0, variables + 1).Select(i => (BigInteger)(i < variables && random.Next(3) == 0 ? 0 : random.Next(-3, 4)))], relations[random.Next(relations.Length)]);

    // Equations as two inequalities, and all of them as "at most" or "below".
    private static List<Row> Inequalities(IEnumerable<Row> rows) => [.. rows.SelectMany(static row => row.Relation switch
    {
        "=" => [row with { Relation = "=<" }, new Row(Array.ConvertAll(row.Factors, BigInteger.Negate), "=<")],
        ">=" => [new Row(Array.ConvertAll(row.Factors, BigInteger.Negate), "=<")],
        ">" => [new Row(Array.ConvertAll(row.Factors, BigInteger.Negate), "<")],
        "=\\=" => [],
        _ => (Row[])[row],
    })];

    private static List<Row> LeaveOut(List<Row> rows, int variable)
    {
        var rest = rows.FindAll(row => row.Factors[variable].IsZero);
        foreach (var up in rows.Where(row => row.Factors[variable].Sign > 0))
        {
            foreach (var down in rows.Where(row => row.Factors[variable].Sign < 0))
            {
                BigInteger[] sum = [.. up.Factors.Zip(down.Factors, (x, y) => (x * -down.Factors[variable]) + (y * up.Factors[variable]))];
                var divisor = sum.Aggregate(BigInteger.Zero, BigInteger.GreatestCommonDivisor);
                rest.Add(new(divisor.IsZero ? sum : Array.ConvertAll(sum, factor => factor / divisor), up.Relation == "<" || down.Relation == "<" ? "<" : "=<"));
            }
        }
        return [.. rest.DistinctBy(static row => string.Join(' ', row.Factors) + row.Relation)];
    }

    private static bool IsPossible(List<Row> rows, int variables)
    {
        for (var i = 0; i < variables; i++)
        {
            rows = LeaveOut(rows, i);
        }
        return rows.TrueForAll(static row => row.Factors[^1].Sign < 0 || (row.Factors[^1].IsZero && row.Relation == "=<"));
    }

    // Something that is not zero can be on either side, and several of those are no harder to keep than each of them.
    private static bool CanHold(Row[] rows, int variables)
    {
        var all = Inequalities(rows);
        return IsPossible(all, variables) && rows.Where(static row => row.Relation == "=\\=").All(row
            => IsPossible([.. all, row with { Relation = "<" }], variables) || IsPossible([.. all, .. Inequalities([row with { Relation = ">" }])], variables));
    }

    private static Row Fixed(int variable, Fraction value, int variables)
        => new([.. Enumerable.Range(0, variables).Select(i => i == variable ? value.Denominator : BigInteger.Zero), -value.Numerator], "=");

    // The largest value of a form, or null when it has none: what is left when the form is a variable of its own and the others are left out.
    private static Fraction? Largest(Row[] rows, BigInteger[] form, int variables)
    {
        var all = Inequalities([.. rows.Select(row => row with { Factors = [.. row.Factors[..^1], 0, row.Factors[^1]] }), new([.. form[..^1], -1, form[^1]], "=")]);
        for (var i = 0; i < variables; i++)
        {
            all = LeaveOut(all, i);
        }
        var above = all.Where(row => row.Factors[variables].Sign > 0).Select(row => Fraction.Of(-row.Factors[^1], row.Factors[variables])).ToList();
        return above.Count == 0 ? null : above.Min();
    }

    private static string Text(Fraction value) => value.ToString();

    private static string? Ask(PrologEngine engine, string query, string name) => engine.Solve(query).FirstOrDefault() is { } solution ? engine.FormatTerm(solution[name]) : null;

    private static void Check(int seed)
    {
        var random = new Random(seed);
        const int Variables = 3;
        const int Wanted = 2;
        string[] names = ["A", "B", "C"];
        var rows = Enumerable.Range(0, 2 + (seed % 4)).Select(_ => RandomRow(random, Variables, ["=<", "=<", ">=", "<", ">", "="])).ToArray();
        if (random.Next(3) == 0)
        {
            // Of what is not in the answer it need not say what it is not.
            var row = RandomRow(random, Variables, ["=\\="]);
            row.Factors[Wanted] = 0;
            rows = [.. rows, row];
        }
        var split = random.Next(rows.Length + 1);
        string Braces(Row[] some) => some.Length == 0 ? "true" : $"{{{string.Join(", ", some.Select(row => row.Text(names)))}}}";
        var goals = new List<string> { Braces(rows[..split]), Braces(rows[split..]) };
        if (random.Next(3) == 0)
        {
            // Bound from outside: to a number, or to another variable.
            var (variable, other) = (random.Next(Variables), random.Next(Variables));
            var number = random.Next(-2, 3);
            goals.Insert(random.Next(goals.Count + 1), $"{names[variable]} = {(other == variable ? $"{number}" : names[other])}");
            rows = [.. rows, new([.. Enumerable.Range(0, Variables + 1).Select(i => (BigInteger)(i == variable ? 1 : other == variable ? (i == Variables ? -number : 0) : i == other ? -1 : 0))], "=")];
        }
        var posted = string.Join(", ", goals);
        var engine = new PrologEngine();
        engine.Consult(Program);

        var isPossible = CanHold(rows, Variables);
        Assert.That(engine.Solve(posted).Any(), Is.EqualTo(isPossible), $"{seed}: {posted}");
        if (!isPossible)
        {
            return;
        }

        // What has to be so is that whose opposite cannot be.
        var claim = RandomRow(random, Variables, ["=<", "<", "=", "=\\="]);
        var opposite = claim with { Relation = claim.Relation switch { "=<" => ">", "<" => ">=", "=" => "=\\=", _ => "=" } };
        Assert.That(engine.Solve($"{posted}, entailed({claim.Text(names)})").Any(), Is.EqualTo(!CanHold([.. rows, opposite], Variables)), $"{seed}: {posted}, entailed({claim.Text(names)})");

        // The limits of a form.
        BigInteger[] form = [.. RandomRow(random, Variables, ["="]).Factors];
        var largest = Largest(rows, form, Variables);
        var expression = $"{string.Join(" + ", names.Select((name, i) => $"({form[i]}) * {name}"))} + ({form[^1]})";
        Assert.That(Ask(engine, $"{posted}, sup({expression}, Sup)", "Sup"), Is.EqualTo(largest is { } value ? Text(value) : null), $"{seed}: {posted}, sup({expression}, Sup)");

        // A variable that can have one value only has it.
        for (var i = 0; i < Variables; i++)
        {
            BigInteger[] own = [.. Enumerable.Range(0, Variables + 1).Select(j => j == i ? BigInteger.One : BigInteger.Zero)];
            var (high, low) = (Largest(rows, own, Variables), Largest(rows, Array.ConvertAll(own, BigInteger.Negate), Variables));
            var isFixed = high is { } top && low is { } bottom && (top + bottom).IsZero;
            Assert.That(engine.Solve($"{posted}, number({names[i]})").Any(), Is.EqualTo(isFixed), $"{seed}: {posted}, number({names[i]})");
        }

        // What the answer says of the first variables is what the constraints say of them.
        Fraction[] grid = [.. Enumerable.Range(-6, 13).Select(static i => Fraction.Of(i, 2))];
        var expected = grid.SelectMany(a => grid.Select(b => (a, b))).Where(at => CanHold([.. rows, Fixed(0, at.a, Variables), Fixed(1, at.b, Variables)], Variables));
        Assert.That(Ask(engine, $"{posted}, kept([A, B], [{string.Join(", ", grid.Select(Text))}], Points)", "Points"), Is.EqualTo($"[{string.Join(",", expected.Select(static at => $"[{Text(at.a)},{Text(at.b)}]"))}]"), $"{seed}: {posted}");
    }

    [Test]
    public void Systems([Range(0, 9)] int part)
    {
        for (var seed = part * 100; seed < (part + 1) * 100; seed++)
        {
            Check(seed);
        }
    }

    // Two whole numbers and one that need not be, against every pair of the whole ones.
    [Test]
    public void WholeNumbers([Range(0, 3)] int part)
    {
        for (var seed = part * 100; seed < (part + 1) * 100; seed++)
        {
            var random = new Random(seed);
            const int Variables = 3;
            string[] names = ["A", "B", "C"];
            var rows = Enumerable.Range(0, 1 + (seed % 4)).Select(_ => RandomRow(random, Variables, ["=<", ">=", "<", ">", "="]))
                .Concat(Enumerable.Range(0, Variables).SelectMany(static i => ((int, string)[])[(-3, ">="), (3, "=<")], static (i, end) => new Row([.. Enumerable.Range(0, 4).Select(j => j == i ? BigInteger.One : j == 3 ? -end.Item1 : BigInteger.Zero)], end.Item2)))
                .ToArray();
            BigInteger[] form = [.. RandomRow(random, Variables, ["="]).Factors];
            var opposite = Array.ConvertAll(form, BigInteger.Negate);
            Fraction? least = null;
            for (var a = -3; a <= 3; a++)
            {
                for (var b = -3; b <= 3; b++)
                {
                    Row[] here = [.. rows, Fixed(0, a, Variables), Fixed(1, b, Variables)];
                    if (CanHold(here, Variables) && Largest(here, opposite, Variables) is { } most && (least is null || -most < least))
                    {
                        least = -most;
                    }
                }
            }
            var engine = new PrologEngine();
            engine.Consult(Program);
            var query = $"{{{string.Join(", ", rows.Select(row => row.Text(names)))}}}, bb_inf([A, B], {string.Join(" + ", names.Select((name, i) => $"({form[i]}) * {name}"))} + ({form[^1]}), Inf, [X, Y]), integer(X), integer(Y)";
            Assert.That(Ask(engine, query, "Inf"), Is.EqualTo(least is { } value ? Text(value) : null), $"{seed}: {query}");
        }
    }
}
