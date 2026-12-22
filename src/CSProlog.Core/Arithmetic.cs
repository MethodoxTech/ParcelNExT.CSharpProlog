using System.Numerics;

namespace CSProlog;

/// <summary>
/// The value of an arithmetic expression: an integer, a rational number that is not one, or a finite float.
/// </summary>
internal readonly struct Number
{
    private static readonly object floating = new();

    // Null for an integer, "floating" for a float, and else the rational number itself, so that a number is no larger for there being those.
    private readonly object? kind;

    private Number(BigInteger integer, double value, object? kind)
    {
        this.Integer = integer;
        this.Float = value;
        this.kind = kind;
    }

    // Only of an integer.
    public BigInteger Integer { get; }

    // Only of a float.
    public double Float { get; }

    public bool IsInteger => this.kind is null;

    public bool IsFloat => ReferenceEquals(this.kind, floating);

    public bool IsFinite => !this.IsFloat || double.IsFinite(this.Float);

    public bool IsZero => this.IsFloat ? this.Float == 0.0 : this.IsInteger && this.Integer.IsZero;

    // Of an integer or a rational number, as are the two below.
    public BigInteger Numerator => this.kind is Rational rational ? rational.Numerator : this.Integer;

    public BigInteger Denominator => this.kind is Rational rational ? rational.Denominator : BigInteger.One;

    public int Sign => this.IsFloat ? Math.Sign(this.Float) : this.Numerator.Sign;

    public static Number Of(BigInteger value) => new(value, 0.0, null);

    public static Number OfFraction(BigInteger numerator, BigInteger denominator) => Of(Rational.Of(numerator, denominator));

    // An infinite result is float_overflow and NaN is undefined. The values inf and nan come only from those constants, through OfConstant.
    public static Number Of(double value)
        => double.IsNaN(value) ? throw PrologErrors.EvaluationError("undefined")
        : double.IsInfinity(value) ? throw PrologErrors.EvaluationError("float_overflow")
        : new(default, value, floating);

    public static Number OfConstant(double value) => new(default, value, floating);

    public static Number Of(Term number) => number switch
    {
        Integer integer => Of(integer.Value),
        Rational rational => new(default, 0.0, rational),
        Float value => new(default, value.Value, floating),
        _ => throw new ArgumentException("Not a number.", nameof(number)),
    };

    public double ToDouble() => this.IsFloat ? this.Float : this.IsInteger ? Of(DotNet10.ToDouble(this.Integer)).Float : Arithmetic.Quotient(this.Numerator, this.Denominator);

    // For working with inf and nan, where a large integer may as well be infinite.
    public double ToDoubleOrInfinite() => this.IsFloat ? this.Float : this.IsInteger ? (double)this.Integer : this.ToDouble();

    public Term ToTerm() => this.kind is null ? new Integer(this.Integer) : this.kind as Term ?? new Float(this.Float);

    // The value of a finite number as a fraction. The denominator of a float is a power of two.
    public (BigInteger Numerator, BigInteger Denominator) ToFraction()
    {
        if (!this.IsFloat)
        {
            return (this.Numerator, this.Denominator);
        }
        var bits = BitConverter.DoubleToInt64Bits(this.Float);
        var exponent = (int)((bits >> 52) & 0x7FF);
        var mantissa = bits & 0xFFFFFFFFFFFFF;
        var value = new BigInteger(exponent == 0 ? mantissa : mantissa | (1L << 52)) * (bits < 0 ? -1 : 1);
        var shift = Math.Max(exponent, 1) - 1075;
        return shift >= 0 ? (value << shift, BigInteger.One) : (value, BigInteger.One << -shift);
    }

    // Compares the exact values, so a large integer is not rounded to a float first.
    public static int Compare(Number x, Number y)
        => x.IsInteger && y.IsInteger ? x.Integer.CompareTo(y.Integer)
        : x.IsFloat && y.IsFloat ? x.Float.CompareTo(y.Float)
        : x.IsInteger && y.IsFloat ? CompareExact(x.Integer, y.Float)
        : x.IsFloat && y.IsInteger ? -CompareExact(y.Integer, x.Float)
        : CompareFractions(x, y);

    private static int CompareFractions(Number x, Number y)
    {
        if (!x.IsFinite || !y.IsFinite)
        {
            return x.ToDoubleOrInfinite().CompareTo(y.ToDoubleOrInfinite());
        }
        var (a, b) = (x.ToFraction(), y.ToFraction());
        return (a.Numerator * b.Denominator).CompareTo(b.Numerator * a.Denominator);
    }

    private static int CompareExact(BigInteger integer, double value)
    {
        if (!double.IsFinite(value))
        {
            return value > 0 ? -1 : 1;
        }
        var floor = Math.Floor(value);
        var order = integer.CompareTo(new BigInteger(floor));
        return order != 0 ? order : floor == value ? 0 : -1;
    }
}

/// <summary>
/// Evaluates arithmetic expressions for <c>is/2</c> and the comparison predicates.
/// </summary>
internal static class Arithmetic
{
    // Integers up to 2^53 turn into a double without rounding.
    private static readonly BigInteger maxExactInteger = BigInteger.One << 53;

    public static void Register(PrologEngine engine)
    {
        engine.DefineDeterministicPredicate("is", 2, static (context, arguments) => context.Unify(arguments[0], Evaluate(context, arguments[1]).ToTerm()));
        DefineComparison(engine, "=:=", static order => order == 0);
        DefineComparison(engine, "=\\=", static order => order != 0);
        DefineComparison(engine, "<", static order => order < 0);
        DefineComparison(engine, ">", static order => order > 0);
        DefineComparison(engine, "=<", static order => order <= 0);
        DefineComparison(engine, ">=", static order => order >= 0);
    }

    private static void DefineComparison(PrologEngine engine, string name, Func<int, bool> test)
        => engine.DefineDeterministicPredicate(name, 2, (context, arguments) => test(Number.Compare(Evaluate(context, arguments[0]), Evaluate(context, arguments[1]))));

    public static BigInteger EvaluateInteger(PredicateContext context, Term expression) => RequireInteger(Evaluate(context, expression));

    public static Number Evaluate(PredicateContext context, Term expression)
    {
        var term = context.Resolve(expression);
        if (term is Compound && !DeepRecursion.HasRoom())
        {
            return DeepRecursion.Continue((context, term), static state => Evaluate(state.context, state.term));
        }
        return term switch
        {
            Integer integer => Number.Of(integer.Value),
            Float or Rational => Number.Of(term),
            Var => throw PrologErrors.InstantiationError(),
            Atom atom => EvaluateConstant(context, atom.Name) ?? EvaluateUserFunction(context, atom.Name) ?? throw PrologErrors.TypeError("evaluable", new PredicateIndicator(atom.Name, 0).ToTerm()),
            // One character stands for its code, as in X is "a" and X is [97].
            PrologString { Text: var text } when Text.Character(term) is { } character => Number.Of(new BigInteger(character.Value)),
            PrologString => throw PrologErrors.TypeError("character", term),
            Opaque => throw PrologErrors.TypeError("evaluable", term),
            Compound { IsListCell: true } cell when context.Resolve(cell.ArgumentSpan[1]) is Atom { Name: Atom.EmptyListName } => Evaluate(context, cell.ArgumentSpan[0]),
            Compound { ArgumentSpan.Length: 1 } compound
                => EvaluateUnary(context, compound.Name, Evaluate(context, compound.ArgumentSpan[0]))
                ?? EvaluateUserFunction(context, compound.Name, compound.ArgumentSpan[0])
                ?? throw PrologErrors.TypeError("evaluable", PredicateIndicator.Of(compound).ToTerm()),
            Compound { ArgumentSpan.Length: 2 } compound
                => EvaluateBinary(compound.Name, Evaluate(context, compound.ArgumentSpan[0]), Evaluate(context, compound.ArgumentSpan[1]), context.Engine.Iso)
                ?? EvaluateUserFunction(context, compound.Name, compound.ArgumentSpan)
                ?? throw PrologErrors.TypeError("evaluable", PredicateIndicator.Of(compound).ToTerm()),
            Compound { Name: "powm", ArgumentSpan.Length: 3 } compound => Number.Of(BigInteger.ModPow(
                EvaluateInteger(context, compound.ArgumentSpan[0]), EvaluateInteger(context, compound.ArgumentSpan[1]), EvaluateInteger(context, compound.ArgumentSpan[2]))),
            Compound compound => EvaluateUserFunction(context, compound.Name, compound.ArgumentSpan) ?? throw PrologErrors.TypeError("evaluable", PredicateIndicator.Of(compound).ToTerm()),
        };
    }

    // A function that arithmetic_function/1 declared: a predicate that takes the values of the arguments and gives the result as its last argument.
    // It runs as a query of its own, and only its first answer counts.
    private static Number? EvaluateUserFunction(PredicateContext context, string name, params ReadOnlySpan<Term> arguments)
    {
        if (!context.GetState<EverydayState>().ArithmeticFunctions.Contains(new(name, arguments.Length)))
        {
            return null;
        }
        var result = new Var("Result");
        var goal = new Term[arguments.Length + 1];
        for (var i = 0; i < arguments.Length; i++)
        {
            goal[i] = Evaluate(context, arguments[i]).ToTerm();
        }
        goal[^1] = result;
        foreach (var solution in context.Engine.Solve(new Compound(name, goal), context.CancellationToken))
        {
            return Evaluate(context, solution[result]);
        }
        throw PrologErrors.EvaluationError("undefined");
    }

    public static Number Add(Number x, Number y) => EvaluateBinary("+", x, y, iso: false)!.Value;

    public static double RandomFloat(PredicateContext context)
    {
        // Between 0 and 1, and neither of them.
        while (true)
        {
            if (context.GetState<EverydayState>().Random.NextDouble() is > 0.0 and var value)
            {
                return value;
            }
        }
    }

    public static BigInteger RandomBelow(PredicateContext context, BigInteger limit)
    {
        if (limit.Sign <= 0)
        {
            throw PrologErrors.TypeError("not_less_than_one", new Integer(limit));
        }
        var random = context.GetState<EverydayState>().Random;
        if (limit <= long.MaxValue)
        {
            return random.NextInt64((long)limit);
        }

        // Numbers of as many bits as the limit, until one is below it.
        var bits = (int)limit.GetBitLength();
        var bytes = new byte[(bits / 8) + 1];
        while (true)
        {
            random.NextBytes(bytes);
            var value = new BigInteger(bytes, isUnsigned: true) & ((BigInteger.One << bits) - 1);
            if (value < limit)
            {
                return value;
            }
        }
    }

    // The largest integer whose power is not further from zero than the value.
    public static BigInteger IntegerRoot(BigInteger value, BigInteger degree)
    {
        if (degree.Sign <= 0)
        {
            throw PrologErrors.TypeError("not_less_than_one", new Integer(degree));
        }
        if (value.Sign < 0)
        {
            return degree.IsEven ? throw PrologErrors.EvaluationError("undefined") : -IntegerRoot(-value, degree);
        }
        if (degree >= value.GetBitLength())
        {
            return value.IsZero ? BigInteger.Zero : BigInteger.One;
        }
        var n = (int)degree;
        var low = BigInteger.One;
        var high = BigInteger.One << (int)((value.GetBitLength() / n) + 1);
        while (high - low > 1)
        {
            var middle = (low + high) >> 1;
            if (BigInteger.Pow(middle, n) <= value)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }
        return low;
    }

    private static Number? EvaluateConstant(PredicateContext context, string name) => name switch
    {
        "pi" => Number.Of(Math.PI),
        "e" => Number.Of(Math.E),
        "inf" or "infinite" => Number.OfConstant(double.PositiveInfinity),
        "nan" => Number.OfConstant(double.NaN),
        "epsilon" => Number.Of(Math.BitIncrement(1.0) - 1.0),
        "max_integer" or "max_tagged_integer" => Number.Of(new BigInteger(long.MaxValue)),
        "min_integer" or "min_tagged_integer" => Number.Of(new BigInteger(long.MinValue)),
        "random" or "random_float" => Number.Of(RandomFloat(context)),
        "cputime" => Number.Of(EverydayBuiltins.CpuTime().TotalSeconds),
        "realtime" => Number.Of(new BigInteger(DateTimeOffset.UtcNow.ToUnixTimeSeconds())),
        _ => null,
    };

    // An operation on inf or nan follows IEEE 754, where 1 + inf is inf. That is no overflow, which is an error.
    private static Number? OnInfinite(string name, double x, double y = 0.0) => name switch
    {
        "-" => Number.OfConstant(x - y),
        "+" => Number.OfConstant(x + y),
        "*" => Number.OfConstant(x * y),
        "/" => Number.OfConstant(x / y),
        "abs" => Number.OfConstant(Math.Abs(x)),
        "float" => Number.OfConstant(x),
        _ => null,
    };

    private static Number? EvaluateUnary(PredicateContext context, string name, Number x) => (x.IsFinite ? null : name == "-" ? OnInfinite("*", x.Float, -1.0) : OnInfinite(name, x.Float)) ?? name switch
    {
        "integer" => Round(x),
        "trunc" => Truncate(x),
        "numerator" => Number.Of(RequireRational(x).Numerator),
        "denominator" => Number.Of(RequireRational(x).Denominator),
        "rational" => x.IsFloat ? Number.OfFraction(x.ToFraction().Numerator, x.ToFraction().Denominator) : x,
        "rationalize" => x.IsFloat ? Rationalize(x.Float) : x,
        "succ" => Number.Of(RequireInteger(x) + 1),
        "msb" => RequireInteger(x).Sign > 0 ? Number.Of(new BigInteger(x.Integer.GetBitLength() - 1)) : throw PrologErrors.TypeError("not_less_than_one", x.ToTerm()),
        "popcount" => RequireInteger(x).Sign >= 0 ? Number.Of(new BigInteger(x.Integer.ToByteArray().Sum(static part => BitOperations.PopCount(part)))) : throw PrologErrors.TypeError("not_less_than_zero", x.ToTerm()),
        "random" => Number.Of(RandomBelow(context, RequireInteger(x))),
        "random_float" => Number.Of(RandomFloat(context)),
        "sinh" => Number.Of(Math.Sinh(x.ToDouble())),
        "cosh" => Number.Of(Math.Cosh(x.ToDouble())),
        "tanh" => Number.Of(Math.Tanh(x.ToDouble())),
        "asinh" => Number.Of(Math.Asinh(x.ToDouble())),
        "acosh" => Number.Of(Math.Acosh(x.ToDouble())),
        "atanh" => Number.Of(Math.Atanh(x.ToDouble())),
        "cot" => x.IsZero ? throw PrologErrors.EvaluationError("undefined") : Number.Of(1.0 / Math.Tan(x.ToDouble())),
        "acot" => Number.Of(Math.Atan(1.0 / x.ToDouble())),
        "log2" => x.ToDouble() <= 0.0 ? throw PrologErrors.EvaluationError("undefined") : Number.Of(Math.Log2(x.ToDouble())),
        "-" => x.IsFloat ? Number.Of(-x.Float) : x.IsInteger ? Number.Of(-x.Integer) : Number.OfFraction(-x.Numerator, x.Denominator),
        "+" => x,
        "abs" => x.IsFloat ? Number.Of(Math.Abs(x.Float)) : x.IsInteger ? Number.Of(BigInteger.Abs(x.Integer)) : Number.OfFraction(BigInteger.Abs(x.Numerator), x.Denominator),
        "sign" => x.IsFloat ? Number.Of((double)Math.Sign(x.Float)) : Number.Of(new BigInteger(x.Sign)),
        "\\" => Number.Of(~RequireInteger(x)),
        "float" => Number.Of(x.ToDouble()),
        "float_integer_part" => Number.Of(Math.Truncate(x.ToDouble())),
        "float_fractional_part" when !x.IsFloat && !x.IsInteger => Number.OfFraction(BigInteger.Remainder(x.Numerator, x.Denominator), x.Denominator),
        "float_fractional_part" => Number.Of(x.ToDouble() - Math.Truncate(x.ToDouble())),
        "truncate" => Truncate(x),
        "round" => Round(x),
        "ceiling" => x.IsFloat ? Number.Of(new BigInteger(Math.Ceiling(x.Float))) : Number.Of(-FloorDivide(-x.Numerator, x.Denominator)),
        "floor" => x.IsFloat ? Number.Of(new BigInteger(Math.Floor(x.Float))) : Number.Of(FloorDivide(x.Numerator, x.Denominator)),
        "sqrt" => Number.Of(Math.Sqrt(x.ToDouble())),
        "sin" => Number.Of(Math.Sin(x.ToDouble())),
        "cos" => Number.Of(Math.Cos(x.ToDouble())),
        "tan" => Number.Of(Math.Tan(x.ToDouble())),
        "asin" => Number.Of(Math.Asin(x.ToDouble())),
        "acos" => Number.Of(Math.Acos(x.ToDouble())),
        "atan" => Number.Of(Math.Atan(x.ToDouble())),
        "exp" => Number.Of(Math.Exp(x.ToDouble())),

        // Math.Log(0) is negative infinity, which would otherwise be reported as float_overflow.
        "log" => x.ToDouble() <= 0.0 ? throw PrologErrors.EvaluationError("undefined") : Number.Of(Math.Log(x.ToDouble())),
        _ => null,
    };

    // Adding, subtracting and multiplying integers is most of the arithmetic of most programs. The method for everything else is large,
    // and .NET clears its many temporary values on every call.
    private static Number? EvaluateBinary(string name, Number x, Number y, bool iso)
    {
        if (x.IsInteger && y.IsInteger && name.Length == 1)
        {
            switch (name[0])
            {
                case '+': return Number.Of(x.Integer + y.Integer);
                case '-': return Number.Of(x.Integer - y.Integer);
                case '*': return Number.Of(x.Integer * y.Integer);
            }
        }
        return EvaluateOther(name, x, y, iso);
    }

    private static Number? EvaluateOther(string name, Number x, Number y, bool iso) => (x.IsFinite && y.IsFinite ? null : OnInfinite(name, x.ToDoubleOrInfinite(), y.ToDoubleOrInfinite())) ?? (x.IsFloat || y.IsFloat ? null : OnFractions(name, x, y)) ?? name switch
    {
        "+" => Number.Of(x.ToDouble() + y.ToDouble()),
        "-" => Number.Of(x.ToDouble() - y.ToDouble()),
        "*" => Number.Of(x.ToDouble() * y.ToDouble()),

        // Two integers give an integer when the division is exact, such as 4 / 2 = 2, and otherwise a float. ISO Prolog always gives a float.
        "/" when !iso && x.IsInteger && y.IsInteger && !y.IsZero && BigInteger.DivRem(x.Integer, y.Integer, out var rest) is var exact && rest.IsZero => Number.Of(exact),
        "/" => Divide(x, NonZero(y)),
        "rdiv" => throw PrologErrors.TypeError("rational", (x.IsFloat ? x : y).ToTerm()),
        "//" => Number.Of(BigInteger.Divide(RequireInteger(x), NonZeroInteger(y))),
        "rem" => Number.Of(BigInteger.Remainder(RequireInteger(x), NonZeroInteger(y))),
        "div" => Number.Of(FloorDivide(RequireInteger(x), NonZeroInteger(y))),
        "mod" => Number.Of(Modulo(RequireInteger(x), NonZeroInteger(y))),
        "min" => Number.Compare(x, y) <= 0 ? x : y,
        "max" => Number.Compare(x, y) >= 0 ? x : y,

        // Integers give an integer, or a float for a negative power, such as 2 ** -1 = 0.5. In ISO Prolog "**" always gives a float, and 2 ^ -1 is an error.
        "^" => !x.IsInteger || !y.IsInteger || (!iso && IsFraction(x, y)) ? FloatPower(x, y) : Number.Of(Power(x.Integer, y.Integer)),
        "**" => iso || !x.IsInteger || !y.IsInteger || IsFraction(x, y) ? FloatPower(x, y) : Number.Of(Power(x.Integer, y.Integer)),
        "gcd" => Number.Of(BigInteger.GreatestCommonDivisor(RequireInteger(x), RequireInteger(y))),
        "lcm" => RequireInteger(x).IsZero || RequireInteger(y).IsZero ? Number.Of(BigInteger.Zero) : Number.Of(BigInteger.Abs(x.Integer * y.Integer) / BigInteger.GreatestCommonDivisor(x.Integer, y.Integer)),
        "plus" => EvaluateBinary("+", x, y, iso),
        "copysign" => Number.Of(Math.CopySign(x.ToDouble(), y.ToDouble())),
        "log" => x.ToDouble() <= 0.0 || y.ToDouble() <= 0.0 ? throw PrologErrors.EvaluationError("undefined") : Number.Of(Math.Log(y.ToDouble()) / Math.Log(x.ToDouble())),
        "getbit" => Number.Of((RequireInteger(x) >> ShiftCount(RequireInteger(y))) & 1),
        "atan2" or "atan" => x.IsZero && y.IsZero ? throw PrologErrors.EvaluationError("undefined") : Number.Of(Math.Atan2(x.ToDouble(), y.ToDouble())),
        "/\\" => Number.Of(RequireInteger(x) & RequireInteger(y)),
        "\\/" => Number.Of(RequireInteger(x) | RequireInteger(y)),
        "xor" => Number.Of(RequireInteger(x) ^ RequireInteger(y)),
        "<<" => Number.Of(RequireInteger(x) << ShiftCount(RequireInteger(y))),
        ">>" => Number.Of(RequireInteger(x) >> ShiftCount(RequireInteger(y))),
        _ => null,
    };

    private static BigInteger RequireInteger(Number value) => value.IsInteger ? value.Integer : throw PrologErrors.TypeError("integer", value.ToTerm());

    private static Number RequireRational(Number value) => value.IsFloat ? throw PrologErrors.TypeError("rational", value.ToTerm()) : value;

    private static Number NonZero(Number value) => value.IsZero ? throw PrologErrors.EvaluationError("zero_divisor") : value;

    private static Number Divide(Number x, Number y)
        => Number.Of(x.IsFloat || y.IsFloat ? x.ToDouble() / y.ToDouble() : Quotient(x.Integer, y.Integer));

    // The float that is nearest to a fraction, or next to it.
    public static double Quotient(BigInteger x, BigInteger y)
    {
        if (BigInteger.Abs(x) <= maxExactInteger && BigInteger.Abs(y) <= maxExactInteger)
        {
            return (double)x / (double)y;
        }

        // Integers that a double cannot hold, such as 10^400 / 10^399, are divided as integers first,
        // keeping about 64 bits of the quotient, and then scaled back.
        var (dividend, divisor) = (BigInteger.Abs(x), BigInteger.Abs(y));
        var shift = (int)(divisor.GetBitLength() - dividend.GetBitLength() + 64);
        var quotient = shift >= 0 ? (dividend << shift) / divisor : dividend / (divisor << -shift);
        var value = Math.ScaleB(DotNet10.ToDouble(quotient), -shift);
        return x.Sign * y.Sign < 0 ? -value : value;
    }

    // What two numbers that are no floats give when it is not up to integers alone, exactly. Null leaves it to the others.
    private static Number? OnFractions(string name, Number x, Number y)
    {
        if (name == "rdiv")
        {
            return Fraction(x.Numerator * y.Denominator, x.Denominator * NonZero(y).Numerator);
        }
        if (x.IsInteger && y.IsInteger)
        {
            return null;
        }
        return name switch
        {
            "+" => Fraction((x.Numerator * y.Denominator) + (y.Numerator * x.Denominator), x.Denominator * y.Denominator),
            "-" => Fraction((x.Numerator * y.Denominator) - (y.Numerator * x.Denominator), x.Denominator * y.Denominator),
            "*" => Fraction(x.Numerator * y.Numerator, x.Denominator * y.Denominator),
            "/" => Fraction(x.Numerator * y.Denominator, x.Denominator * NonZero(y).Numerator),
            "^" or "**" when y.IsInteger => y.Integer.Sign >= 0
                ? Fraction(Power(x.Numerator, y.Integer), Power(x.Denominator, y.Integer))
                : Fraction(Power(x.Denominator, -y.Integer), Power(x.Numerator, -y.Integer)),
            _ => null,
        };

        static Number Fraction(BigInteger numerator, BigInteger denominator) => Number.OfFraction(numerator, denominator);
    }

    // The simplest fraction that is the same float, found along the continued fraction of its exact value.
    public static Number Rationalize(double value)
    {
        var (numerator, denominator) = Number.OfConstant(value).ToFraction();
        var (p0, q0, p, q) = (BigInteger.Zero, BigInteger.One, BigInteger.One, BigInteger.Zero);
        while (!denominator.IsZero)
        {
            var whole = FloorDivide(numerator, denominator);
            (p0, q0, p, q) = (p, q, (whole * p) + p0, (whole * q) + q0);
            if (Quotient(p, q) == value)
            {
                break;
            }
            (numerator, denominator) = (denominator, numerator - (whole * denominator));
        }
        return Number.OfFraction(p, q);
    }

    private static BigInteger NonZeroInteger(Number value) => RequireInteger(value).IsZero ? throw PrologErrors.EvaluationError("zero_divisor") : value.Integer;

    private static Number Truncate(Number x) => Number.Of(x.IsFloat ? new BigInteger(Math.Truncate(x.Float)) : BigInteger.Divide(x.Numerator, x.Denominator));

    // To the nearest integer, and from half way away from zero.
    private static Number Round(Number x)
        => Number.Of(x.IsFloat ? new BigInteger(Math.Round(x.Float, MidpointRounding.AwayFromZero)) : x.IsInteger ? x.Integer : BigInteger.Divide((2 * x.Numerator) + (x.Sign * x.Denominator), 2 * x.Denominator));

    private static Number FloatPower(Number x, Number y)
        => x.IsZero && Number.Compare(y, Number.Of(BigInteger.Zero)) < 0
            ? throw PrologErrors.EvaluationError("zero_divisor")
            : Number.Of(Math.Pow(x.ToDouble(), y.ToDouble()));

    // An integer to a negative power, unless it is 1 or -1, whose powers are integers.
    private static bool IsFraction(Number x, Number y) => y.Integer.Sign < 0 && BigInteger.Abs(x.Integer) > 1;

    public static BigInteger FloorDivide(BigInteger x, BigInteger y)
    {
        var quotient = BigInteger.DivRem(x, y, out var remainder);
        return !remainder.IsZero && (remainder.Sign != y.Sign) ? quotient - 1 : quotient;
    }

    public static BigInteger Modulo(BigInteger x, BigInteger y) => x - (FloorDivide(x, y) * y);

    private static BigInteger Power(BigInteger x, BigInteger y)
    {
        if (y.Sign >= 0)
        {
            if (x.IsZero || x.IsOne)
            {
                return y.IsZero ? BigInteger.One : x;
            }
            if (x == BigInteger.MinusOne)
            {
                return y.IsEven ? BigInteger.One : BigInteger.MinusOne;
            }
            return y <= int.MaxValue ? BigInteger.Pow(x, (int)y) : throw PrologErrors.ResourceError("memory");
        }

        // A negative exponent gives an integer only for 1 and -1.
        if (x.IsOne)
        {
            return BigInteger.One;
        }
        if (x == BigInteger.MinusOne)
        {
            return y.IsEven ? BigInteger.One : BigInteger.MinusOne;
        }
        if (x.IsZero)
        {
            throw PrologErrors.EvaluationError("zero_divisor");
        }
        throw PrologErrors.TypeError("float", new Integer(x));
    }

    private static int ShiftCount(BigInteger count)
        => count >= int.MinValue && count <= int.MaxValue ? (int)count : throw PrologErrors.RepresentationError("max_integer");
}
