using System.Globalization;
using System.Text;

namespace CSProlog;

/// <summary>
/// The text of a term, for the predicates that take text in any form: an atom, a string, a number, or a list of codes or characters.
/// </summary>
internal static class Text
{
    public static string Require(PredicateContext context, Term term, bool lists = true)
        => Of(context, term, lists) ?? throw PrologErrors.InstantiationError();

    // Null for an unbound variable. An error for a term that is not text. A list is text only with "lists".
    public static string? Of(PredicateContext context, Term term, bool lists = true)
    {
        var resolved = context.Resolve(term);
        return resolved is Var ? null
            : OfAtomic(resolved, lists)
            ?? (lists && resolved is Compound { IsListCell: true } ? OfList(context, resolved) : null)
            ?? throw PrologErrors.TypeError(lists ? "text" : "atomic", context.ResolveDeep(resolved));
    }

    // Null for a term that is not atomic. The empty list is no text at all among lists, and otherwise the two characters "[]".
    public static string? OfAtomic(Term term, bool lists = false) => term switch
    {
        Atom { Name: Atom.EmptyListName } when lists => "",
        Atom atom => atom.Name,
        PrologString text => text.Text,
        Integer integer => integer.Value.ToString(CultureInfo.InvariantCulture),
        (Rational or Float) and var number => number.ToString(),
        _ => null,
    };

    public static Term Codes(string text) => ListShape.Build(text.EnumerateRunes().Select(static rune => (Term)new Integer(rune.Value)));

    public static Term Chars(string text) => ListShape.Build(text.EnumerateRunes().Select(static rune => (Term)new Atom(rune.ToString())));

    public static int Length(string text)
    {
        var count = 0;
        foreach (var _ in text.EnumerateRunes())
        {
            count++;
        }
        return count;
    }

    // The code point that a character or a code stands for.
    public static Rune? Character(Term term) => term switch
    {
        Integer { Value: var value } when value >= 0 && value <= 0x10FFFF && Rune.IsValid((int)value) => new Rune((int)value),
        Atom { Name: var name } when IsOneRune(name, out var rune) => rune,
        PrologString { Text: var text } when IsOneRune(text, out var rune) => rune,
        _ => null,
    };

    // Null when the list is not text. An unbound element or rest may still become text, so that is an instantiation error.
    private static string? OfList(PredicateContext context, Term list)
    {
        var shape = ListShape.Of(context, list);
        if (!shape.IsProper)
        {
            return shape.IsPartial ? throw PrologErrors.InstantiationError() : null;
        }
        var builder = new StringBuilder();
        foreach (var item in shape.Items)
        {
            var element = context.Resolve(item);
            if (element is Var)
            {
                throw PrologErrors.InstantiationError();
            }
            if (Character(element) is not { } rune)
            {
                return null;
            }
            builder.Append(rune.ToString());
        }
        return builder.ToString();
    }

    private static bool IsOneRune(string text, out Rune rune)
        => Rune.DecodeFromUtf16(text, out rune, out var consumed) == System.Buffers.OperationStatus.Done && consumed == text.Length;
}
