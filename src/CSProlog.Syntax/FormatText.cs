using System.Globalization;
using System.Numerics;
using System.Text;

namespace CSProlog;

/// <summary>
/// Turns a format text and its arguments into text, as <c>format/2</c> does. The directives are those of SWI-Prolog.
/// </summary>
internal sealed class FormatText(PredicateContext context, SyntaxState state, int startColumn)
{
    // The text of the current line since the last column stop comes after "stopIndex" in the builder. "fills" are the places of ~t in it.
    private readonly StringBuilder builder = new();
    private readonly List<(int Index, Rune Fill)> fills = [];
    private int stopIndex;
    private int stopColumn = startColumn;

    public string Format(string format, IReadOnlyList<Term> arguments)
    {
        var pending = new Queue<Term>(arguments);
        var runes = format.EnumerateRunes().ToArray();
        for (var i = 0; i < runes.Length; i++)
        {
            if (runes[i].Value != '~')
            {
                this.Append(runes[i].ToString());
                continue;
            }
            i++;

            // The numeric argument: digits, a character after a backquote, or an argument of its own with "*".
            BigInteger? argument = null;
            if (i < runes.Length && runes[i].Value == '`' && i + 1 < runes.Length)
            {
                argument = runes[i + 1].Value;
                i += 2;
            }
            else if (i < runes.Length && runes[i].Value == '*')
            {
                argument = Arithmetic.EvaluateInteger(context, Take());
                i++;
            }
            else
            {
                while (i < runes.Length && runes[i].Value is >= '0' and <= '9')
                {
                    argument = ((argument ?? 0) * 10) + (runes[i++].Value - '0');
                }
            }
            if (argument is { } given && (given < 0 || given > int.MaxValue))
            {
                throw PrologErrors.RepresentationError("max_integer");
            }
            var number = (int?)argument;
            var grouped = i < runes.Length && runes[i].Value == ':';
            if (grouped)
            {
                i++;
            }
            if (i >= runes.Length)
            {
                throw Error("truncated format specification");
            }
            this.Directive((char)Math.Min(runes[i].Value, char.MaxValue), number, grouped, Take);
        }
        return pending.Count == 0 ? this.builder.ToString() : throw Error("too many arguments");

        Term Take() => pending.TryDequeue(out var next) ? next : throw Error("not enough arguments");
    }

    private void Directive(char directive, int? number, bool grouped, Func<Term> take)
    {
        switch (directive)
        {
            case '~':
                this.Append("~");
                break;
            case 'w':
                this.Append(this.Written(take(), WriteOptions.Write));
                break;
            case 'p':
            case 'q':
                this.Append(this.Written(take(), WriteOptions.Writeq));
                break;
            case 'k':
                this.Append(this.Written(take(), WriteOptions.Canonical));
                break;
            case 'W':
                var term = take();
                this.Append(this.Written(term, SyntaxBuiltins.ReadWriteOptions(context, take())));
                break;
            case 'a':
                this.Append(Text.Require(context, take(), lists: false));
                break;
            case 's':
                var text = Text.Require(context, take());
                this.Append(number is { } width ? FitTo(text, width) : text);
                break;
            case 'c':
                var code = context.Resolve(take());
                var character = Text.Character(code) ?? throw (code is Var ? PrologErrors.InstantiationError() : PrologErrors.TypeError("character_code", context.ResolveDeep(code)));
                this.Append(string.Concat(Enumerable.Repeat(character.ToString(), number ?? 1)));
                break;
            case 'd':
                this.Append(Grouped(this.IntegerOf(take()), number ?? 0, grouped ? 3 : 0, ","));
                break;
            case 'D':
                this.Append(Grouped(this.IntegerOf(take()), number ?? 0, 3, grouped ? "_" : ","));
                break;
            case 'I':
                this.Append(Grouped(this.IntegerOf(take()), 0, number ?? 3, "_"));
                break;
            case 'f' or 'e' or 'g' or 'F' or 'E' or 'G':
                this.Append(FormatNumber(Arithmetic.Evaluate(context, take()), directive, number ?? 6));
                break;
            case 'r' or 'R':
                this.Append(InRadix(this.IntegerOf(take()), number ?? 8, directive == 'R'));
                break;
            case 'n':
                this.Append(new string('\n', number ?? 1));
                break;
            case 'N':
                this.Append(this.Column() == 0 ? "" : "\n");
                break;
            case 'i':
                take();
                break;
            case '@':
                var goal = context.ResolveDeep(take());
                this.Append(state.CaptureQueries(() => context.Engine.Solve(goal, context.CancellationToken).Any()));
                break;
            case 't':
                this.fills.Add((this.builder.Length, new Rune(number ?? ' ')));
                break;
            case '|':
                this.Stop(number ?? this.Column());
                break;
            case '+':
                this.Stop(this.stopColumn + (number ?? 8));
                break;
            default:
                throw Error("unknown directive ~" + directive);
        }
    }

    private static PrologException Error(string message)
        => new(new Compound("error", new Compound("format", new PrologString(message)), new Var("_"))) { IsOfTheEngine = true };

    private string Written(Term term, WriteOptions options) => new TermWriter(state.Operators, options, resolve: context.Resolve).Format(term);

    private BigInteger IntegerOf(Term term) => Arithmetic.EvaluateInteger(context, term);

    // A new line starts the columns again.
    private void Append(string text)
    {
        this.builder.Append(text);
        var lineEnd = text.LastIndexOf('\n');
        if (lineEnd >= 0)
        {
            this.stopIndex = this.builder.Length - (text.Length - lineEnd - 1);
            this.stopColumn = 0;
            this.fills.Clear();
        }
    }

    private int Column() => this.stopColumn + Text.Length(this.builder.ToString(this.stopIndex, this.builder.Length - this.stopIndex));

    // Pads the text since the last stop up to the column. The space goes to the places of ~t, the last ones first when it does not divide evenly,
    // and after the text when there are none. Text that is already past the column stays as it is.
    private void Stop(int column)
    {
        var missing = column - this.Column();
        if (missing > 0)
        {
            if (this.fills.Count == 0)
            {
                this.fills.Add((this.builder.Length, new Rune(' ')));
            }
            for (var i = this.fills.Count - 1; i >= 0; i--)
            {
                var share = (missing / this.fills.Count) + (this.fills.Count - 1 - i < missing % this.fills.Count ? 1 : 0);
                this.builder.Insert(this.fills[i].Index, string.Concat(Enumerable.Repeat(this.fills[i].Fill.ToString(), share)));
            }
        }
        this.stopColumn = this.Column();
        this.stopIndex = this.builder.Length;
        this.fills.Clear();
    }

    // Exactly as long as the width: cut, or with spaces after it.
    private static string FitTo(string text, int width)
    {
        var runes = text.EnumerateRunes().Take(width).ToList();
        return string.Concat(runes) + new string(' ', width - runes.Count);
    }

    // "decimals" puts a decimal point that many digits from the right, so that cents can be printed as euros. Digits before it are grouped.
    private static string Grouped(BigInteger value, int decimals, int group, string separator)
    {
        var digits = BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture).PadLeft(decimals + 1, '0');
        var (whole, fraction) = (digits[..^decimals], digits[^decimals..]);
        if (group > 0)
        {
            for (var i = whole.Length - group; i > 0; i -= group)
            {
                whole = whole.Insert(i, separator);
            }
        }
        return (value.Sign < 0 ? "-" : "") + whole + (decimals > 0 ? "." + fraction : "");
    }

    private static string InRadix(BigInteger value, int radix, bool upper)
    {
        if (radix is < 2 or > 36)
        {
            throw PrologErrors.DomainError("radix", new Integer(radix));
        }
        var digits = new StringBuilder();
        var rest = BigInteger.Abs(value);
        do
        {
            rest = BigInteger.DivRem(rest, radix, out var digit);
            digits.Insert(0, (char)(digit < 10 ? '0' + (int)digit : (upper ? 'A' : 'a') + (int)digit - 10));
        }
        while (!rest.IsZero);
        return (value.Sign < 0 ? "-" : "") + digits;
    }

    private static string FormatNumber(Number number, char directive, int digits)
    {
        if (!number.IsFinite)
        {
            return TermFormatter.FormatFloat(number.Float);
        }
        return directive switch
        {
            'f' or 'F' => Fixed(number, digits),
            'e' or 'E' => Exponential(number.ToDouble(), digits, directive),
            _ => Shorter(number.ToDouble(), digits == 0 ? 1 : digits, directive == 'g' ? 'e' : 'E'),
        };
    }

    // Worked out on the exact value, so a large integer keeps all its digits. Half goes to the even digit, as in C.
    private static string Fixed(Number number, int digits)
    {
        var (numerator, denominator) = Exact(number);
        var scaled = BigInteger.DivRem(BigInteger.Abs(numerator) * BigInteger.Pow(10, digits), denominator, out var rest);
        var half = (rest * 2).CompareTo(denominator);
        if (half > 0 || (half == 0 && !scaled.IsEven))
        {
            scaled++;
        }
        var text = Grouped(scaled, digits, 0, "");
        return numerator.Sign < 0 || (number.IsFloat && double.IsNegative(number.Float)) ? "-" + text : text;
    }

    // The value of a float as a fraction, whose denominator is a power of two.
    private static (BigInteger Numerator, BigInteger Denominator) Exact(Number number)
    {
        if (!number.IsFloat)
        {
            return (number.Integer, BigInteger.One);
        }
        var bits = BitConverter.DoubleToInt64Bits(number.Float);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var mantissa = bits & 0xFFFFFFFFFFFFF;
        var value = new BigInteger(exponent == 0 ? mantissa : mantissa | (1L << 52)) * (bits < 0 ? -1 : 1);
        var shift = Math.Max(exponent, 1) - 1075;
        return shift >= 0 ? (value << shift, BigInteger.One) : (value, BigInteger.One << -shift);
    }

    // As C writes it, with at least two digits in the exponent: 1.667e+01.
    private static string Exponential(double value, int digits, char letter)
    {
        var text = value.ToString("E" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        var mark = text.IndexOf('E', StringComparison.Ordinal);
        var exponent = int.Parse(text.AsSpan(mark + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return text[..mark] + letter + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
    }

    // %g of C: a number of significant digits, without zeros at the end, and with an exponent only when it is small or large.
    private static string Shorter(double value, int digits, char letter)
    {
        var exponential = Exponential(value, digits - 1, letter);
        var mark = exponential.IndexOf(letter, StringComparison.Ordinal);
        var exponent = int.Parse(exponential.AsSpan(mark + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return exponent < -4 || exponent >= digits
            ? WithoutZeros(exponential[..mark]) + exponential[mark..]
            : WithoutZeros(Fixed(Number.Of(value), digits - 1 - exponent));

        static string WithoutZeros(string text) => text.Contains('.', StringComparison.Ordinal) ? text.TrimEnd('0').TrimEnd('.') : text;
    }
}
