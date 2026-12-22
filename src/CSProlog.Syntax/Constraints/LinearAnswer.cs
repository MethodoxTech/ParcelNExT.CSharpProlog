namespace CSProlog;

/// <summary>
/// What the constraints of a net say of some of its variables, with the others left out and nothing said twice.
/// </summary>
/// <remarks>
/// A variable that nobody asked for is left out of the inequalities the way Joseph Fourier and Theodore Motzkin did it: every inequality that keeps it down is
/// added to every one that keeps it up. That can make very many of them, most of which say nothing new, so those go after each step.
/// </remarks>
internal sealed class LinearAnswer
{
    // Past this many inequalities the variables stay in after all.
    private const int MaxBounds = 400;

    private readonly LinearNet net;
    private readonly CancellationToken cancellationToken;
    private readonly HashSet<int> wanted;
    private readonly List<(int Column, LinearForm Form)> equations = [];
    private readonly LinearWriter writer;
    private List<(LinearForm Form, bool IsStrict)> bounds;
    private List<LinearForm> different;

    private LinearAnswer(LinearNet net, IEnumerable<int> wanted, Func<int, Term> variableOf)
    {
        this.net = net;
        this.cancellationToken = net.Context.CancellationToken;
        this.wanted = [.. wanted, .. net.Waiting.SelectMany(static rule => rule.Columns)];
        this.writer = new(net.Store.IsReal, variableOf);
        this.bounds = [.. net.Store.Bounds];
        this.different = [.. net.Store.Different];
    }

    // One term for each constraint. Null for "wanted" asks for all the variables.
    public static List<Term> Tell(LinearNet net, IEnumerable<int>? wanted, Func<int, Term> variableOf)
    {
        var answer = new LinearAnswer(net, wanted ?? Enumerable.Range(0, net.Variables.Count), variableOf);
        answer.Solve();
        answer.LeaveOut();
        return answer.Write();
    }

    // The equations between the variables that are wanted. The others are what they are in terms of those, as far as there are equations enough.
    private void Solve()
    {
        var open = new List<LinearForm>();
        for (var i = 0; i < this.net.Variables.Count; i++)
        {
            if (this.net.Variables[i] is Var && !this.net.Store.IsOpen(i) && this.wanted.Contains(i))
            {
                open.Add(LinearForm.Add(this.net.Store.Forms[i], LinearForm.OfColumn(i), -1));
            }
        }
        while (open.Count > 0)
        {
            // Those first that take a variable away which is not wanted.
            var at = Math.Max(0, open.FindIndex(form => Array.Exists(form.Terms, term => !this.wanted.Contains(term.Column))));
            var form = open[at];
            open.RemoveAt(at);
            if (form.IsConstant)
            {
                continue;
            }
            var isLeftOut = Array.Exists(form.Terms, term => !this.wanted.Contains(term.Column));
            var (column, own) = form.Solve(isLeftOut ? column => !this.wanted.Contains(column) : null);
            open = open.ConvertAll(other => other.Substitute(column, own));
            this.bounds = this.bounds.ConvertAll(bound => (bound.Form.Substitute(column, own), bound.IsStrict));
            this.different = this.different.ConvertAll(other => other.Substitute(column, own));
            for (var i = 0; i < this.equations.Count; i++)
            {
                this.equations[i] = (this.equations[i].Column, this.equations[i].Form.Substitute(column, own));
            }
            if (!isLeftOut)
            {
                this.equations.Add((column, own));
            }
        }
    }

    private void LeaveOut()
    {
        var isClean = false;
        while (true)
        {
            // The one that makes the fewest new ones.
            var best = (Column: -1, Count: int.MaxValue);
            foreach (var column in this.bounds.SelectMany(static bound => bound.Form.Terms).Select(static term => term.Column).Distinct())
            {
                if (!this.wanted.Contains(column))
                {
                    var (up, down) = (this.bounds.Count(bound => bound.Form.FactorOf(column).Sign > 0), this.bounds.Count(bound => bound.Form.FactorOf(column).Sign < 0));
                    best = (up * down) - up - down < best.Count ? (column, (up * down) - up - down) : best;
                }
            }
            if (!isClean && (best.Column < 0 || best.Count > 0))
            {
                // Before there are more of them, and at the end.
                this.TakeAwayRedundant();
                isClean = true;
                continue;
            }
            if (best.Column < 0 || this.bounds.Count + best.Count > MaxBounds)
            {
                break;
            }
            var rest = this.bounds.FindAll(bound => bound.Form.FactorOf(best.Column).IsZero);
            foreach (var above in this.bounds.Where(bound => bound.Form.FactorOf(best.Column).Sign > 0))
            {
                foreach (var below in this.bounds.Where(bound => bound.Form.FactorOf(best.Column).Sign < 0))
                {
                    var sum = LinearForm.Add(above.Form.Times(-below.Form.FactorOf(best.Column)), below.Form, above.Form.FactorOf(best.Column));
                    if (!sum.IsConstant)
                    {
                        rest.Add((sum, above.IsStrict || below.IsStrict));
                    }
                }
            }
            this.bounds = rest;
            isClean = false;
        }

        // What a variable must not be says nothing of the others, as long as there is room for it.
        this.different.RemoveAll(form => Array.Exists(form.Terms, term => !this.wanted.Contains(term.Column)));
        this.different.RemoveAll(form =>
        {
            var store = this.StoreOf(this.bounds);
            return !store.AddEquation(form);
        });
    }

    private void TakeAwayRedundant()
    {
        for (var i = this.bounds.Count - 1; i >= 0; i--)
        {
            this.cancellationToken.ThrowIfCancellationRequested();
            var (form, isStrict) = this.bounds[i];
            var others = this.bounds.ToList();
            others.RemoveAt(i);
            if (!this.StoreOf(others).AddBound(form.Times(-1), !isStrict))
            {
                this.bounds.RemoveAt(i);
            }
        }
    }

    private LinearStore StoreOf(List<(LinearForm Form, bool IsStrict)> bounds) => this.net.Store.With(bounds);

    private List<Term> Write()
    {
        var goals = new List<Term>();
        foreach (var (column, form) in this.equations.OrderBy(static equation => equation.Column))
        {
            goals.Add(new Compound("=", this.writer.Write(LinearForm.OfColumn(column)), this.writer.Write(form)));
        }
        foreach (var (form, isStrict) in this.bounds.OrderBy(static bound => bound.Form.Terms.Length).ThenBy(static bound => bound.Form.Terms[0].Column))
        {
            goals.Add(this.writer.Compare(Polynomial.Of(form), isStrict ? LinearRelation.Below : LinearRelation.AtMost));
        }
        goals.AddRange(this.different.Select(form => this.writer.Compare(Polynomial.Of(form), LinearRelation.NotEqual)));
        goals.AddRange(this.net.Waiting.Select(rule => rule.ToGoal(this.writer)));
        return goals;
    }
}
