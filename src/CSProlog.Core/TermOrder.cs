namespace CSProlog;

/// <summary>
/// Compares terms in the standard order: variables, then numbers, then atoms, then strings, then compound terms.
/// It is ISO's, with strings where SWI-Prolog has them.
/// Integers and floats are compared by value.
/// </summary>
internal static class TermOrder
{
    public static int Compare(Bindings bindings, Term left, Term right)
    {
        var pairs = default(TermPairs);
        return Compare(bindings, left, right, ref pairs);
    }

    private static int Compare(Bindings bindings, Term left, Term right, ref TermPairs pairs)
    {
        if (!DeepRecursion.HasRoom())
        {
            return DeepRecursion.Continue((bindings, left, right, pairs), static state => Compare(state.bindings, state.left, state.right, ref state.pairs));
        }
        // Loops on the last argument, so that long lists do not overflow the stack.
        while (true)
        {
            var a = Bindings.Resolve(left);
            var b = Bindings.Resolve(right);
            if (ReferenceEquals(a, b))
            {
                return 0;
            }
            var rank = Rank(a).CompareTo(Rank(b));
            if (rank != 0)
            {
                return rank;
            }
            switch (a, b)
            {
                case (Var variableA, Var variableB):
                    return bindings.GetVariableOrder(variableA).CompareTo(bindings.GetVariableOrder(variableB));
                case (Integer integerA, Integer integerB):
                    return integerA.Value.CompareTo(integerB.Value);
                case (Integer or Rational or Float, Integer or Rational or Float):
                    return CompareNumbers(a, b);
                case (Atom atomA, Atom atomB):
                    return string.CompareOrdinal(atomA.Name, atomB.Name);
                case (PrologString textA, PrologString textB):
                    return string.CompareOrdinal(textA.Text, textB.Text);
                case (Opaque, Opaque):
                    return a.GetHashCode().CompareTo(b.GetHashCode());
                case (Compound compoundA, Compound compoundB):
                    if (!pairs.Add(compoundA, compoundB))
                    {
                        return 0;
                    }
                    var argumentsA = compoundA.ArgumentSpan;
                    var argumentsB = compoundB.ArgumentSpan;
                    var order = argumentsA.Length.CompareTo(argumentsB.Length);
                    if (order == 0)
                    {
                        order = string.CompareOrdinal(compoundA.Name, compoundB.Name);
                    }
                    for (var i = 0; order == 0 && i < argumentsA.Length - 1; i++)
                    {
                        order = Compare(bindings, argumentsA[i], argumentsB[i], ref pairs);
                    }
                    if (order != 0)
                    {
                        return order;
                    }
                    left = argumentsA[^1];
                    right = argumentsB[^1];
                    break;
                default:
                    return 0;
            }
        }
    }

    // Numbers are ordered by value. A float comes before an integer or a rational number of the same value, and -0.0 before 0.0.
    private static int CompareNumbers(Term a, Term b)
    {
        var order = Number.Compare(Number.Of(a), Number.Of(b));
        return order != 0 ? order : (a, b) switch
        {
            (Float floatA, Float floatB) => double.IsNegative(floatB.Value).CompareTo(double.IsNegative(floatA.Value)),
            (Float, Integer or Rational) => -1,
            (Integer or Rational, Float) => 1,
            _ => 0,
        };
    }

    private static int Rank(Term term) => term switch
    {
        Var => 0,
        Integer or Rational or Float => 1,
        Atom => 2,
        PrologString or Opaque => 3,
        Compound => 4,
    };
}
