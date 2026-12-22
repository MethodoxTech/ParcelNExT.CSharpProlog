using System.Globalization;
using System.Numerics;
using System.Text;

namespace CSProlog;

/// <summary>
/// Builtin predicates for strings, and for text in any form. They work as SWI-Prolog documents them.
/// Lengths and positions count Unicode code points.
/// </summary>
internal static class TextBuiltins
{
    // The types of char_type/2 that say something about a character. A type with a value, such as digit(W), is in ValueOfType.
    private static readonly (string Name, Func<Rune, bool> Holds)[] characterTypes =
    [
        ("alnum", Rune.IsLetterOrDigit),
        ("alpha", Rune.IsLetter),
        ("csym", static c => Rune.IsLetterOrDigit(c) || c.Value == '_'),
        ("csymf", static c => Rune.IsLetter(c) || c.Value == '_'),
        ("ascii", static c => c.IsAscii),
        ("white", static c => c.Value is ' ' or '\t'),
        ("cntrl", Rune.IsControl),
        ("digit", static c => c.Value is >= '0' and <= '9'),
        ("space", Rune.IsWhiteSpace),
        ("end_of_line", static c => c.Value is >= 10 and <= 13),
        ("newline", static c => c.Value == '\n'),
        ("lower", Rune.IsLower),
        ("upper", Rune.IsUpper),
        ("punct", static c => IsGraph(c) && !Rune.IsLetterOrDigit(c)),
        ("graph", IsGraph),
        ("print", static c => IsGraph(c) || c.Value == ' '),
        ("period", static c => c.Value is '.' or '?' or '!'),
        ("quote", static c => c.Value is '\'' or '"' or '`'),
        ("paren", static c => c.Value is '(' or ')' or '[' or ']' or '{' or '}'),
    ];

    private static readonly string[] characterTypesWithValue = ["digit", "xdigit", "code", "lower", "upper", "to_lower", "to_upper", "paren"];

    public static void Register(PrologEngine engine)
    {
        engine.DefineNondeterministicPredicate("string_concat", 3, static (context, arguments) => Concat(context, arguments, NewString), library: true);
        engine.DefineNondeterministicPredicate("text_concat", 3, TextConcat, library: true);
        engine.DefineNondeterministicPredicate("sub_string", 5, static (context, arguments) => AtomBuiltins.Sub(context, arguments, NewString), library: true);
        engine.DefineDeterministicPredicate("string_length", 2, static (context, arguments)
            => context.Unify(arguments[1], new Integer(Text.Length(Text.Require(context, arguments[0])))), library: true);
        engine.DefineDeterministicPredicate("string_chars", 2, static (context, arguments) => Convert(context, arguments, Text.Chars), library: true);
        engine.DefineDeterministicPredicate("string_codes", 2, static (context, arguments) => Convert(context, arguments, Text.Codes), library: true);
        engine.DefineDeterministicPredicate("string_to_atom", 2, static (context, arguments) => Convert(context, arguments, NewAtom), library: true);
        engine.DefineDeterministicPredicate("text_to_string", 2, static (context, arguments)
            => context.Unify(arguments[1], NewString(Text.Require(context, arguments[0]))), library: true);
        engine.DefineDeterministicPredicate("atom_string", 2, static (context, arguments)
            => Text.Of(context, arguments[0]) is { } text ? context.Unify(arguments[1], NewString(text)) : context.Unify(arguments[0], NewAtom(Text.Require(context, arguments[1]))), library: true);
        engine.DefineDeterministicPredicate("atom_number", 2, AtomNumber, library: true);
        engine.DefineDeterministicPredicate("number_string", 2, NumberString, library: true);
        engine.DefineDeterministicPredicate("string_code", 3, StringCode, library: true);
        engine.DefineDeterministicPredicate("string_lower", 2, static (context, arguments)
            => context.Unify(arguments[1], NewString(Text.Require(context, arguments[0]).ToLowerInvariant())), library: true);
        engine.DefineDeterministicPredicate("string_upper", 2, static (context, arguments)
            => context.Unify(arguments[1], NewString(Text.Require(context, arguments[0]).ToUpperInvariant())), library: true);
        engine.DefineDeterministicPredicate("downcase_atom", 2, static (context, arguments)
            => context.Unify(arguments[1], NewAtom(Text.Require(context, arguments[0]).ToLowerInvariant())), library: true);
        engine.DefineDeterministicPredicate("upcase_atom", 2, static (context, arguments)
            => context.Unify(arguments[1], NewAtom(Text.Require(context, arguments[0]).ToUpperInvariant())), library: true);
        engine.DefineDeterministicPredicate("split_string", 4, SplitString, library: true);
        engine.DefineDeterministicPredicate("atomic_list_concat", 2, static (context, arguments)
            => context.Unify(arguments[1], NewAtom(Join(context, ListShape.RequireProper(context, arguments[0]), "") ?? throw PrologErrors.InstantiationError())), library: true);
        engine.DefineDeterministicPredicate("atomic_list_concat", 3, AtomicListConcat, library: true);
        engine.DefineNondeterministicPredicate("char_type", 2, static (context, arguments) => CharacterType(context, arguments, static rune => NewAtom(rune.ToString())), library: true);
        engine.DefineNondeterministicPredicate("code_type", 2, static (context, arguments) => CharacterType(context, arguments, static rune => new Integer(rune.Value)), library: true);
    }

    private static Term NewString(string text) => new PrologString(text);

    private static Term NewAtom(string text) => new Atom(text);

    // string_codes(String, Codes) and its like: from the string when it is known, and from the other form when it is not.
    private static bool Convert(PredicateContext context, IReadOnlyList<Term> arguments, Func<string, Term> convert)
        => Text.Of(context, arguments[0]) is { } text ? context.Unify(arguments[1], convert(text)) : context.Unify(arguments[0], NewString(Text.Require(context, arguments[1])));

    public static IEnumerable<bool> Concat(PredicateContext context, IReadOnlyList<Term> arguments, Func<string, Term> make)
    {
        var first = Text.Of(context, arguments[0], lists: false);
        var second = Text.Of(context, arguments[1], lists: false);
        if (first is not null && second is not null)
        {
            var whole = context.Resolve(arguments[2]);
            yield return context.Last(whole is Var ? context.Unify(whole, make(first + second)) : Text.OfAtomic(whole) == first + second);
            yield break;
        }
        var text = Text.Require(context, arguments[2], lists: false);
        if (first is not null)
        {
            yield return context.Last(text.StartsWith(first, StringComparison.Ordinal) && context.Unify(arguments[1], make(text[first.Length..])));
            yield break;
        }
        if (second is not null)
        {
            yield return context.Last(text.EndsWith(second, StringComparison.Ordinal) && context.Unify(arguments[0], make(text[..^second.Length])));
            yield break;
        }
        foreach (var start in AtomBuiltins.RuneStarts(text))
        {
            var fits = context.Unify(arguments[0], make(text[..start])) && context.Unify(arguments[1], make(text[start..]));
            yield return start == text.Length ? context.Last(fits) : fits;
        }
    }

    // The result is a string when one of the parts is, and otherwise an atom.
    private static IEnumerable<bool> TextConcat(PredicateContext context, IReadOnlyList<Term> arguments)
        => Concat(context, arguments, arguments.Any(argument => context.Resolve(argument) is PrologString) ? NewString : NewAtom);

    // Fails for text that is not a number. The text has no layout around the number, unlike that of number_codes/2.
    private static bool AtomNumber(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        if (Text.Of(context, arguments[0]) is { } text)
        {
            return text.Length > 0 && !char.IsWhiteSpace(text[0]) && AtomBuiltins.TryParseNumber(text) is { } number && context.Unify(arguments[1], number);
        }
        return context.Unify(arguments[0], NewAtom(OfNumber(context, arguments[1])));
    }

    private static bool NumberString(PredicateContext context, IReadOnlyList<Term> arguments)
        => Text.Of(context, arguments[1]) is { } text
            ? AtomBuiltins.TryParseNumber(text.Trim()) is { } number && context.Unify(arguments[0], number)
            : context.Unify(arguments[1], NewString(OfNumber(context, arguments[0])));

    private static string OfNumber(PredicateContext context, Term term) => context.Resolve(term) switch
    {
        (Integer or Rational or Float) and var number => Text.OfAtomic(number)!,
        Var => throw PrologErrors.InstantiationError(),
        var other => throw PrologErrors.TypeError("number", context.ResolveDeep(other)),
    };

    private static bool StringCode(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var index = TermBuiltins.RequireNonNegative(context, arguments[0]);
        var text = Text.Require(context, arguments[1]);
        return index >= 1 && index <= Text.Length(text)
            && context.Unify(arguments[2], new Integer(text.EnumerateRunes().ElementAt((int)index - 1).Value));
    }

    // Splits at each separator, and takes the padding off both ends of the whole and of each part. When a separator is padding too,
    // the padding at the start of a part reaches over the separators that follow, so several of them in a row act as one.
    private static bool SplitString(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var text = Text.Require(context, arguments[0]);
        var separators = Text.Require(context, arguments[1]).EnumerateRunes().ToHashSet();
        var padding = Text.Require(context, arguments[2]).EnumerateRunes().ToHashSet();
        var runes = text.EnumerateRunes().ToArray();
        var (start, end) = Strip(0, runes.Length);
        var parts = new List<Term>();
        while (true)
        {
            while (start < end && padding.Contains(runes[start]))
            {
                start++;
            }
            var stop = start;
            while (stop < end && !separators.Contains(runes[stop]))
            {
                stop++;
            }
            var (from, to) = Strip(start, stop);
            parts.Add(NewString(string.Concat(runes[from..to])));
            if (stop == end)
            {
                return context.Unify(arguments[3], ListShape.Build(parts));
            }
            start = stop + 1;
        }

        (int Start, int End) Strip(int from, int to)
        {
            while (from < to && padding.Contains(runes[from]))
            {
                from++;
            }
            while (from < to && padding.Contains(runes[to - 1]))
            {
                to--;
            }
            return (from, to);
        }
    }

    // Joins the list when all of it is known, and otherwise splits the atom.
    private static bool AtomicListConcat(PredicateContext context, IReadOnlyList<Term> arguments)
    {
        var separator = Text.Require(context, arguments[1], lists: false);
        var list = ListShape.Of(context, arguments[0]);
        if (list.IsProper && Join(context, list.Items, separator) is { } joined)
        {
            var whole = context.Resolve(arguments[2]);
            return whole is Var ? context.Unify(whole, NewAtom(joined)) : Text.OfAtomic(whole) == joined;
        }
        if (separator.Length == 0)
        {
            throw PrologErrors.DomainError("non_empty_atom", context.Resolve(arguments[1]));
        }
        var text = Text.Require(context, arguments[2], lists: false);
        return context.Unify(arguments[0], ListShape.Build(text.Split(separator).Select(NewAtom)));
    }

    // Null when an element is unbound.
    private static string? Join(PredicateContext context, IEnumerable<Term> items, string separator)
    {
        var parts = new List<string>();
        foreach (var item in items)
        {
            if (Text.Of(context, item, lists: false) is not { } part)
            {
                return null;
            }
            parts.Add(part);
        }
        return string.Join(separator, parts);
    }

    private static bool IsGraph(Rune c) => !Rune.IsWhiteSpace(c) && !Rune.IsControl(c)
        && Rune.GetUnicodeCategory(c) is not (UnicodeCategory.OtherNotAssigned or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.Format);

    private static IEnumerable<bool> CharacterType(PredicateContext context, IReadOnlyList<Term> arguments, Func<Rune, Term> make)
    {
        var character = context.Resolve(arguments[0]);
        var type = context.Resolve(arguments[1]);
        if (type is not (Var or Atom or Compound { ArgumentSpan.Length: 1 })
            || (type is Atom atom && !characterTypes.Any(known => known.Name == atom.Name))
            || (type is Compound compound && !characterTypesWithValue.Contains(compound.Name)))
        {
            throw PrologErrors.DomainError("char_type", context.ResolveDeep(type));
        }
        if (character is not Var)
        {
            var rune = Text.Character(character) ?? throw PrologErrors.TypeError("character", context.ResolveDeep(character));
            foreach (var answer in TypesOf(rune))
            {
                yield return type is Var ? answer : context.Last(answer);
            }
            yield break;
        }

        // The character is asked for, so each one that there is gets its turn.
        for (var code = 0; code <= 0x10FFFF; code++)
        {
            if (!Rune.IsValid(code))
            {
                continue;
            }
            if (code % 1024 == 0)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
            }
            var rune = new Rune(code);
            foreach (var answer in TypesOf(rune))
            {
                if (answer)
                {
                    yield return context.Unify(character, make(rune));
                }
            }
        }

        IEnumerable<bool> TypesOf(Rune rune)
        {
            foreach (var (name, holds) in characterTypes)
            {
                if (type is Var ? holds(rune) && context.Unify(type, NewAtom(name)) : type is Atom known && known.Name == name && holds(rune))
                {
                    yield return true;
                }
            }
            foreach (var name in characterTypesWithValue)
            {
                if (type is Atom || (type is Compound known && known.Name != name))
                {
                    continue;
                }
                if (ValueOfType(name, rune, make) is { } value)
                {
                    yield return context.Unify(type, new Compound(name, value));
                }
            }
        }
    }

    // digit(Weight), xdigit(Weight), code(Code), lower(Upper) for a lowercase letter, upper(Lower) for an uppercase one, and so on.
    private static Term? ValueOfType(string name, Rune rune, Func<Rune, Term> make)
    {
        var c = rune.Value;
        return name switch
        {
            "digit" => c is >= '0' and <= '9' ? new Integer(c - '0') : null,
            "xdigit" => rune.IsAscii && char.IsAsciiHexDigit((char)c) ? new Integer(int.Parse(rune.ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture)) : null,
            "code" => new Integer(c),
            "lower" => Rune.IsLower(rune) ? make(Rune.ToUpperInvariant(rune)) : null,
            "upper" => Rune.IsUpper(rune) ? make(Rune.ToLowerInvariant(rune)) : null,
            "to_lower" => make(Rune.ToLowerInvariant(rune)),
            "to_upper" => make(Rune.ToUpperInvariant(rune)),
            _ => c switch
            {
                '(' => make(new(')')),
                '[' => make(new(']')),
                '{' => make(new('}')),
                _ => null,
            },
        };
    }
}
