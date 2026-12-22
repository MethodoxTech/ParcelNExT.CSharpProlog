using System.Globalization;
using System.Numerics;
using System.Text;

namespace CSProlog;

/// <summary>
/// Builtin predicates for atoms and characters. They take a number or a string where ISO Prolog wants an atom, as SWI-Prolog does.
/// Lengths and positions count Unicode code points.
/// </summary>
internal static class AtomBuiltins
{
    public static void Register(PrologEngine engine)
    {
        engine.DefineDeterministicPredicate("atom_length", 2, AtomLength);
        engine.DefineNondeterministicPredicate("atom_concat", 3, static (context, arguments) => TextBuiltins.Concat(context, arguments, static text => new Atom(text)));
        engine.DefineNondeterministicPredicate("sub_atom", 5, static (context, arguments) => Sub(context, arguments, static text => new Atom(text)));
        engine.DefineDeterministicPredicate("atom_chars", 2, static (context, arguments) => AtomText(context, arguments, TextKind.Chars));
        engine.DefineDeterministicPredicate("atom_codes", 2, static (context, arguments) => AtomText(context, arguments, TextKind.Codes));
        engine.DefineDeterministicPredicate("char_code", 2, CharCode);
        engine.DefineDeterministicPredicate("number_chars", 2, static (context, arguments) => NumberText(context, arguments, TextKind.Chars));
        engine.DefineDeterministicPredicate("number_codes", 2, static (context, arguments) => NumberText(context, arguments, TextKind.Codes));
    }

    private enum TextKind
    {
        Chars,
        Codes,
    }

    private static bool AtomLength(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var text = Text.Require(context, arguments[0], lists: false);
        var length = context.Resolve(arguments[1]);
        if (length is not Var)
        {
            TermBuiltins.RequireNonNegative(context, length);
        }
        return context.Unify(length, new Integer(Text.Length(text)));
    }

    // sub_atom/5 and sub_string/5, which differ in what they make of the part they find.
    public static IEnumerable<bool> Sub(PredicateContext context, IReadOnlyList<Term> arguments, Func<string, Term> make)
    {
        var text = Text.Require(context, arguments[0], lists: false);
        var starts = RuneStarts(text);
        var count = starts.Length - 1;
        var bounds = new[] { arguments[1], arguments[2], arguments[3] }.Select(argument => OptionalNonNegative(context, argument)).ToArray();
        var sub = Text.Of(context, arguments[4], lists: false);

        // A position or a length past the end of the atom has no answer. It may not fit in an int.
        if (bounds.Any(bound => bound > count))
        {
            yield break;
        }
        var (before, length, after) = ((int?)bounds[0], (int?)bounds[1], (int?)bounds[2]);

        if (sub is not null)
        {
            // The part is whole code points, so a match that starts at a code point boundary also ends at one.
            var subCount = Text.Length(sub);
            var place = NextMatch(0);
            while (place >= 0)
            {
                var following = NextMatch(place + 1);
                var fits = Answer(place, subCount);
                yield return following < 0 ? context.Last(fits) : fits;
                place = following;
            }
            yield break;

            // -1 when there is no more. A place that is given leaves one place to look at.
            int NextMatch(int from)
            {
                var last = Math.Min(before ?? count, count - subCount);
                for (var b = Math.Max(from, before ?? 0); b <= last; b++)
                {
                    if (text.AsSpan(starts[b]).StartsWith(sub, StringComparison.Ordinal))
                    {
                        return b;
                    }
                }
                return -1;
            }
        }

        // Two of the three numbers say what the third is.
        if (after is { } rest && (before ?? length) is not null)
        {
            (before, length) = (before ?? count - rest - length, length ?? count - rest - before);
            if (before < 0 || length < 0)
            {
                yield break;
            }
        }
        // Tells the last answer, after which nothing is left to come back for.
        bool IsLast(int b, int l) => after is { } end ? b == (before ?? count - end)
            : b + l == count ? before is not null || length is not null || b == count
            : before is not null && length is not null;

        for (var b = before ?? 0; b <= (before ?? count); b++)
        {
            for (var l = length ?? (after is { } left ? count - b - left : 0); l >= 0 && b + l <= count && l <= (length ?? count); l++)
            {
                if (after is not null && count - b - l != after)
                {
                    break;
                }
                var fits = Answer(b, l) && context.Unify(arguments[4], make(text[starts[b]..starts[b + l]]));
                yield return IsLast(b, l) ? context.Last(fits) : fits;
            }
        }

        bool Answer(int b, int l)
            => context.Unify(arguments[1], new Integer(b))
            && context.Unify(arguments[2], new Integer(l))
            && context.Unify(arguments[3], new Integer(count - b - l));
    }

    private static bool AtomText(PredicateContext context, IReadOnlyList<Term> arguments, TextKind kind)
    {
        var atom = context.Resolve(arguments[0]);
        return atom switch
        {
            Atom or Integer or Rational or Float or PrologString => context.Unify(arguments[1], ToList(Text.OfAtomic(atom)!, kind)),
            Var => context.Unify(atom, new Atom(FromList(context, arguments[1], kind))),
            _ => throw PrologErrors.TypeError("atom", context.ResolveDeep(atom)),
        };
    }

    private static bool CharCode(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var character = context.Resolve(arguments[0]);
        if (character is not Var)
        {
            return context.Unify(arguments[1], new Integer(RequireCharacter(context, character).Value));
        }
        var code = context.Resolve(arguments[1]);
        return code is Var ? throw PrologErrors.InstantiationError() : context.Unify(character, new Atom(RequireCode(context, code).ToString()));
    }

    private static bool NumberText(PredicateContext context, IReadOnlyList<Term> arguments, TextKind kind)
    {
        if (context.Resolve(arguments[0]) is not (Var or Integer or Rational or Float) and var notNumber)
        {
            throw PrologErrors.TypeError("number", context.ResolveDeep(notNumber));
        }
        var shape = ListShape.Of(context, arguments[1]);
        if (shape.IsProper && shape.Items.All(item => context.Resolve(item) is not Var))
        {
            return context.Unify(arguments[0], ParseNumber(FromList(context, arguments[1], kind)));
        }
        return context.Resolve(arguments[0]) switch
        {
            Integer integer => context.Unify(arguments[1], ToList(integer.Value.ToString(CultureInfo.InvariantCulture), kind)),
            (Rational or Float) and var number => context.Unify(arguments[1], ToList(number.ToString()!, kind)),
            Var => throw PrologErrors.InstantiationError(),
            var other => throw PrologErrors.TypeError("number", context.ResolveDeep(other)),
        };
    }

    // Reads a number the way Prolog writes it, such as "42", "-7", "0x1F", "1r3", or "1.5e10", with optional leading layout.
    private static Term ParseNumber(string text)
    {
        var span = text.AsSpan().TrimStart();
        var negative = span.StartsWith("-");
        if (negative || span.StartsWith("+"))
        {
            span = span[1..];
        }
        if (IsFloatText(span))
        {
            var value = double.Parse(span, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture);
            return double.IsFinite(value) ? new Float(negative ? -value : value) : throw PrologErrors.SyntaxError("illegal_number");
        }
        if (span.IndexOf('r') is > 0 and var line && !span[..line].ContainsAnyExceptInRange('0', '9') && line + 1 < span.Length && !span[(line + 1)..].ContainsAnyExceptInRange('0', '9'))
        {
            return ParseInteger(span[(line + 1)..], negative: false) is { IsZero: false } denominator ? Rational.Of(ParseInteger(span[..line], negative), denominator) : throw PrologErrors.SyntaxError("illegal_number");
        }
        return new Integer(ParseInteger(span, negative));
    }

    // Null for text that is not a number.
    public static Term? TryParseNumber(string text)
    {
        try
        {
            return ParseNumber(text);
        }
        catch (PrologException)
        {
            return null;
        }
    }

    // Digits, a dot, digits, and an optional exponent, such as "1.5" or "1.0e-3". "1.", ".5", and "1e3" are not floats.
    private static bool IsFloatText(ReadOnlySpan<char> text)
    {
        var dot = text.IndexOf('.');
        if (dot <= 0 || text[..dot].ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }
        var rest = text[(dot + 1)..];
        var fraction = rest.IndexOfAnyExceptInRange('0', '9');
        if (fraction == 0 || (fraction < 0 && rest.IsEmpty))
        {
            return false;
        }
        if (fraction < 0)
        {
            return true;
        }
        var exponent = rest[fraction..];
        if (exponent[0] is not ('e' or 'E'))
        {
            return false;
        }
        exponent = exponent[1..];
        if (!exponent.IsEmpty && exponent[0] is '+' or '-')
        {
            exponent = exponent[1..];
        }
        return !exponent.IsEmpty && !exponent.ContainsAnyExceptInRange('0', '9');
    }

    private static BigInteger ParseInteger(ReadOnlySpan<char> span, bool negative)
    {
        var radix = span switch
        {
            ['0', 'x', ..] => 16,
            ['0', 'o', ..] => 8,
            ['0', 'b', ..] => 2,
            _ => 10,
        };
        var digits = radix == 10 ? span : span[2..];
        if (digits.IsEmpty)
        {
            throw PrologErrors.SyntaxError("illegal_number");
        }
        var value = BigInteger.Zero;
        foreach (var c in digits)
        {
            var digit = char.IsAsciiDigit(c) ? c - '0' : char.IsAsciiLetter(c) ? char.ToLowerInvariant(c) - 'a' + 10 : int.MaxValue;
            if (digit >= radix)
            {
                throw PrologErrors.SyntaxError("illegal_number");
            }
            value = (value * radix) + digit;
        }
        return negative ? -value : value;
    }

    private static Term ToList(string text, TextKind kind)
        => ListShape.Build(text.EnumerateRunes().Select(rune => kind == TextKind.Chars ? (Term)new Atom(rune.ToString()) : new Integer(rune.Value)));

    private static string FromList(PredicateContext context, Term list, TextKind kind)
    {
        var builder = new StringBuilder();
        Span<char> chars = stackalloc char[2];
        foreach (var item in ListShape.RequireProper(context, list))
        {
            var element = context.Resolve(item);
            if (element is Var)
            {
                throw PrologErrors.InstantiationError();
            }
            var rune = kind == TextKind.Chars ? RequireCharacter(context, element) : RequireCode(context, element);
            builder.Append(chars[..rune.EncodeToUtf16(chars)]);
        }
        return builder.ToString();
    }

    private static Rune RequireCharacter(PredicateContext context, Term term)
    {
        if (term is Atom atom && Rune.DecodeFromUtf16(atom.Name, out var rune, out var consumed) == System.Buffers.OperationStatus.Done && consumed == atom.Name.Length)
        {
            return rune;
        }
        throw PrologErrors.TypeError("character", context.ResolveDeep(term));
    }

    private static Rune RequireCode(PredicateContext context, Term term)
    {
        if (term is not Integer integer)
        {
            throw PrologErrors.TypeError("integer", context.ResolveDeep(term));
        }
        return integer.Value >= 0 && integer.Value <= 0x10FFFF && Rune.IsValid((int)integer.Value)
            ? new Rune((int)integer.Value)
            : throw PrologErrors.RepresentationError("character_code");
    }

    private static BigInteger? OptionalNonNegative(PredicateContext context, Term term)
        => context.Resolve(term) is Var ? null : TermBuiltins.RequireNonNegative(context, term);

    // The UTF-16 index where each code point starts, and the length of the text at the end. Positions count code points.
    public static int[] RuneStarts(string text)
    {
        var starts = new List<int>(text.Length + 1);
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            starts.Add(index);
            index += rune.Utf16SequenceLength;
        }
        starts.Add(text.Length);
        return [.. starts];
    }
}
