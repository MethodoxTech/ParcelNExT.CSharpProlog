namespace CSProlog.Test;

// Tabled predicates against plain ways to the same answers, which have nothing in common with how the machine does it.
public class TablingRandomTest
{
    // Shortest routes in a random network, with the rule written in every way, against trying every place in between (Floyd and Warshall).
    [Test]
    public void Is_ShortestRoute_ThatOfTryingEveryPlace([Range(0, 9)] int part)
    {
        for (var seed = part * 40; seed < (part + 1) * 40; seed++)
        {
            var random = new Random(seed);
            var places = random.Next(2, 9);
            var roads = new int?[places, places];
            List<string> program = [":- dynamic road/3. least(A, B, C) :- C is min(A, B). better(A, B) :- B < A."];
            for (var i = random.Next(1, places * 3); i > 0; i--)
            {
                program.Add(NewRoad() + ".");
            }
            program.Add($":- table cost(_, _, {random.Next(3) switch { 0 => "min", 1 => "lattice(least/3)", _ => "po(better/2)" }}).");
            string[] rules =
            [
                "cost(X, Y, C) :- road(X, Y, C).",
                random.Next(5) switch
                {
                    0 => "cost(X, Y, C) :- cost(X, Z, A), road(Z, Y, B), C is A + B.",
                    1 => "cost(X, Y, C) :- road(X, Z, A), cost(Z, Y, B), C is A + B.",
                    2 => "cost(X, Y, C) :- cost(X, Z, A), cost(Z, Y, B), C is A + B.",
                    3 => "cost(X, Y, C) :- longer(X, Y, C). longer(X, Y, C) :- cost(X, Z, A), road(Z, Y, B), C is A + B.",
                    _ => "cost(X, Y, C) :- longer(X, Y, C). :- table longer(_, _, min). longer(X, Y, C) :- road(X, Z, A), cost(Z, Y, B), C is A + B.",
                },
            ];
            random.Shuffle(rules);
            program.AddRange(rules);
            program.Add(":- table route(_, _, min). route(X, Y, C-[X, Y]) :- road(X, Y, C). route(X, Y, C-[X|R]) :- road(X, Z, A), route(Z, Y, B-R), C is A + B.");
            var engine = new PrologEngine();
            engine.Consult(string.Join("\n", program));
            for (var question = 0; question < 4; question++)
            {
                if (question > 1 && random.Next(3) == 0)
                {
                    engine.Solve($"assertz({NewRoad()})").Any().Is(true);
                }
                var from = random.Next(places);
                var expected = Shortest().Where(route => route.From == from).Select(static route => $"{route.To}: {route.Cost}").Order().ToList();
                engine.Solve($"cost({from}, Y, C)").Select(static answer => $"{answer["Y"]}: {answer["C"]}").Order().Is(expected, $"seed {seed}");
                engine.Solve($"route({from}, Y, C-R), findall(D, (append(_, [A, B|_], R), aggregate_all(min(E), road(A, B, E), D)), Ds), sum_list(Ds, C)")
                    .Select(static answer => $"{answer["Y"]}: {answer["C"]}").Order().Is(expected, $"seed {seed}");
                engine.Solve("cost(_, _, _)").Count().Is(Shortest().Count(), $"seed {seed}");
            }

            string NewRoad()
            {
                var (from, to, cost) = (random.Next(places), random.Next(places), random.Next(1, 20));
                roads[from, to] = Math.Min(roads[from, to] ?? cost, cost);
                return $"road({from}, {to}, {cost})";
            }

            IEnumerable<(int From, int To, int Cost)> Shortest()
            {
                var costs = (int?[,])roads.Clone();
                for (var between = 0; between < places; between++)
                {
                    for (var i = 0; i < places * places; i++)
                    {
                        var (from, to) = (i / places, i % places);
                        if (costs[from, between] + costs[between, to] is { } cost && (costs[from, to] is not { } known || cost < known))
                        {
                            costs[from, to] = cost;
                        }
                    }
                }
                return from start in Enumerable.Range(0, places) from end in Enumerable.Range(0, places) where costs[start, end] is not null select (start, end, costs[start, end]!.Value);
            }
        }
    }

    private const int Things = 4;
    private const int Predicates = 4;

    private sealed record Literal(string Name, string[] Arguments, bool IsNegated = false)
    {
        public string Text(Func<string, string>? value = null) => this.Arguments.Length == 0 ? this.Name : $"{this.Name}({string.Join(", ", this.Arguments.Select(value ?? (static argument => argument)))})";
    }

    private sealed record Rule(Literal Head, List<Literal> Body);

    // Programs of a few rules over four things that call each other in any way, against their well-founded model worked out from every rule with every value in it.
    [Test]
    public void Is_AnyProgram_ItsWellFoundedModel([Values] bool negations, [Range(0, 9)] int part)
    {
        var uncertain = 0;
        for (var seed = part * 100; seed < (part + 1) * 100; seed++)
        {
            var random = new Random(seed);
            var arities = Enumerable.Range(0, Predicates).Select(_ => (random.Next(5) + 1) / 2).ToArray();
            var facts = new HashSet<string>(from x in Enumerable.Range(0, Things) from y in Enumerable.Range(0, Things) where random.Next(4) == 0 select $"e({x}, {y})");
            facts.UnionWith(from x in Enumerable.Range(0, Things) where random.Next(2) == 0 select $"f({x})");
            var rules = Enumerable.Range(0, Predicates).SelectMany(p => Enumerable.Range(0, random.Next(1, 4)).Select(_ => RandomRule(random, arities, p, negations))).ToList();

            // A rule that comes back to itself has to be tabled. Of the others, some are.
            var isTabled = Array.ConvertAll(arities, _ => random.Next(4) > 0);
            for (var p = 0; p < Predicates; p++)
            {
                isTabled[p] |= ComesBack(p, p, []);
            }
            var engine = new PrologEngine();
            engine.Consult(string.Join("\n", [
                ":- dynamic e/2, f/1.",
                .. Enumerable.Range(0, Predicates).Where(p => isTabled[p]).Select(p => $":- table p{p}/{arities[p]}."),
                .. facts.Select(static fact => fact + "."),
                .. rules.Select(rule => $"{rule.Head.Text()} :- {string.Join(", ", rule.Body.Select(literal => (literal.IsNegated ? random.Next(2) == 0 ? "\\+ " : "tnot " : "") + literal.Text()).Select(static text => text.StartsWith("tnot ") ? $"tnot({text[5..]})" : text))}."),
            ]));
            var (certain, possible) = WellFoundedModel(rules, facts);
            for (var question = 0; question < 5; question++)
            {
                var p = random.Next(Predicates);
                var asked = new Literal($"p{p}", [.. Enumerable.Range(0, arities[p]).Select(i => random.Next(3) == 0 ? $"{random.Next(Things)}" : random.Next(4) == 0 ? "A" : i == 0 ? "A" : "B")]);
                var expected = Values().Select(value => asked.Text(name => char.IsLetter(name[0]) ? value(name == "A" ? "X" : "Y") : name)).Distinct()
                    .Where(possible.Contains).Select(atom => certain.Contains(atom) ? atom : atom + ", undefined");
                var answers = engine.Solve(asked.Text(), new CancellationTokenSource(TimeSpan.FromSeconds(60)).Token)
                    .Select(answer => asked.Text(name => char.IsLetter(name[0]) ? answer[name].ToString()! : name) + string.Concat(answer.Residue.Select(static goal => ", " + goal))).ToList();
                uncertain += answers.Count(static answer => answer.EndsWith("undefined"));
                if (isTabled[p])
                {
                    answers.Distinct().Count().Is(answers.Count, $"seed {seed}, {asked.Text()}");
                }

                // One that is not tabled can give an answer once as certain and once as uncertain.
                answers.RemoveAll(answer => answer.EndsWith("undefined") && answers.Contains(answer.Replace(", undefined", "")));
                answers.Distinct().Order(StringComparer.Ordinal).Is(expected.Order(StringComparer.Ordinal), $"seed {seed}, {asked.Text()}");
            }

            bool ComesBack(int from, int to, HashSet<int> seen) => rules.Where(rule => rule.Head.Name == $"p{from}").SelectMany(static rule => rule.Body).Where(static literal => literal.Name[0] == 'p')
                .Select(static literal => literal.Name[1] - '0').Any(next => !isTabled[next] && (next == to || (seen.Add(next) && ComesBack(next, to, seen))));
        }
        (uncertain > 0).Is(negations);
    }

    private static Rule RandomRule(Random random, int[] arities, int predicate, bool negations)
    {
        string[] names = ["X", "Y", "Z"];
        var bound = new List<string>();
        var body = new List<Literal>();
        for (var i = random.Next(1, 4); i > 0; i--)
        {
            // A negation asks only about what has a value by then.
            var isNegated = negations && random.Next(3) == 0;
            var which = random.Next(Predicates + 2);
            var (name, arity) = which < Predicates ? ($"p{which}", arities[which]) : which == Predicates ? ("e", 2) : ("f", 1);
            var literal = new Literal(name, [.. Enumerable.Range(0, arity).Select(_ => isNegated ? OneOf(5) : random.Next(6) == 0 ? $"{random.Next(Things)}" : names[random.Next(3)])], isNegated);
            body.Add(literal);
            bound = isNegated ? bound : [.. bound.Union(literal.Arguments.Where(static argument => char.IsLetter(argument[0])))];
        }
        return new(new($"p{predicate}", [.. Enumerable.Range(0, arities[predicate]).Select(_ => OneOf(8))]), body);

        string OneOf(int chances) => bound.Count > 0 && random.Next(chances) > 0 ? bound[random.Next(bound.Count)] : $"{random.Next(Things)}";
    }

    // The value of each variable, in every way.
    private static IEnumerable<Func<string, string>> Values() => Enumerable.Range(0, Things * Things * Things)
        .Select(static number => (Func<string, string>)(name => name switch { "X" => $"{number % Things}", "Y" => $"{number / Things % Things}", "Z" => $"{number / Things / Things}", _ => name }));

    // What is true, and what is not false. Each comes from the other: what is not false is all that follows when only a negation of something true fails.
    private static (HashSet<string> Certain, HashSet<string> Possible) WellFoundedModel(List<Rule> rules, HashSet<string> facts)
    {
        var ground = (from rule in rules
                      from value in Values()
                      select (Head: rule.Head.Text(value), Asked: rule.Body.Where(static literal => !literal.IsNegated).Select(literal => literal.Text(value)).ToList(),
                          Denied: rule.Body.Where(static literal => literal.IsNegated).Select(literal => literal.Text(value)).ToList())).ToList();
        var certain = new HashSet<string>(facts);
        while (true)
        {
            var possible = Consequences(certain);
            var next = Consequences(possible);
            if (next.SetEquals(certain))
            {
                return (certain, possible);
            }
            certain = next;
        }

        HashSet<string> Consequences(HashSet<string> denying)
        {
            var found = new HashSet<string>(facts);
            var before = -1;
            while (found.Count != before)
            {
                before = found.Count;
                found.UnionWith([.. ground.Where(rule => rule.Asked.TrueForAll(found.Contains) && !rule.Denied.Exists(denying.Contains)).Select(static rule => rule.Head)]);
            }
            return found;
        }
    }
}
