using System.Runtime.CompilerServices;

namespace CSProlog;

/// <summary>
/// What the syntax package keeps for each engine.
/// </summary>
internal sealed class SyntaxState
{
    // What with_output_to/2 is collecting in each running query. Kept with the query, so that one that is given up in the middle leaves nothing behind.
    private readonly ConditionalWeakTable<PredicateContext, Stack<OutputTarget>> captures = [];
    private OutputTarget target = new(Console.Out);

    public OperatorTable Operators { get; } = new();

    public TextWriter Output
    {
        get => this.target.Writer;
        set => this.target = new(value);
    }

    // What a search for whole numbers is handed over to when it turns out to be a hard one. Null when the engine is to do all of it.
    public FiniteDomainSearch? FiniteDomainSearch { get; set; }

    // How often a search may fail before it is a hard one.
    public int SearchPatience { get; set; }

    // The value of the double_quotes flag: "codes", "chars", "atom", or "string".
    public string DoubleQuotes { get; set; } = "string";

    // Where the running query writes to.
    public OutputTarget TargetOf(PredicateContext context) => this.captures.TryGetValue(context, out var stack) && stack.TryPeek(out var capture) ? capture : this.target;

    public void BeginCapture(PredicateContext context) => this.captures.GetOrCreateValue(context).Push(new(new StringWriter()));

    public string EndCapture(PredicateContext context)
        => this.captures.TryGetValue(context, out var stack) && stack.TryPop(out var capture) ? capture.Writer.ToString()! : "";

    // Runs work that starts queries of its own, and gives what they write.
    public string CaptureQueries(Action work)
    {
        var outer = this.target;
        this.target = new(new StringWriter());
        try
        {
            work();
            return this.target.Writer.ToString()!;
        }
        finally
        {
            this.target = outer;
        }
    }

    // Gets the state of the engine. The first time, it adds the state and the predicates of the syntax package.
    public static SyntaxState Of(PrologEngine engine)
    {
        if (engine.TryGetState<SyntaxState>(out var state))
        {
            return state;
        }
        state = CreateWithoutLibrary(engine);
        PrologLibrary.Everyday.AddTo(engine);
        return state;
    }

    // For reading the library itself, which is written with these predicates.
    public static SyntaxState CreateWithoutLibrary(PrologEngine engine)
    {
        var state = new SyntaxState();
        engine.AddState(state);
        SyntaxBuiltins.Register(engine);
        return state;
    }
}

/// <summary>
/// A place that output goes to. It knows the column that the next character goes in, which <c>format/2</c> needs for its column stops.
/// </summary>
internal sealed class OutputTarget(TextWriter writer)
{
    public TextWriter Writer { get; } = writer;

    public int Column { get; private set; }

    public void Write(string text)
    {
        this.Writer.Write(text);
        var lineEnd = text.LastIndexOf('\n');
        this.Column = (lineEnd < 0 ? this.Column : 0) + Text.Length(text[(lineEnd + 1)..]);
    }

    public void WriteLine(string text = "") => this.Write(text + this.Writer.NewLine);
}
