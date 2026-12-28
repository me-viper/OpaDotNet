using System.Globalization;
using System.Numerics;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Number with an optional unit of any size, e.g. <c>1.5e3Ki</c>.
/// </summary>
internal readonly struct GoAmount
{
    // Limits OPA has for numbers.
    private const int MaxExponentDigits = 6;

    private const int MaxBinaryExponent = 100_000;

    // Numbers with a larger decimal exponent are always out of range.
    private const int MaxDecimalExponent = MaxBinaryExponent / 3;

    private const int FloatPrecision = 64;

    private readonly BigInteger _numerator;

    private readonly BigInteger _denominator;

    public string Unit { get; }

    private GoAmount(BigInteger numerator, BigInteger denominator, string unit)
    {
        _numerator = numerator;
        _denominator = denominator;
        Unit = unit;
    }

    /// <exception cref="FormatException">Amount is malformed or out of range.</exception>
    public static GoAmount Parse(string s)
    {
        if (s.Contains(' '))
            throw new FormatException("Spaces not allowed in resource strings");

        var unitIndex = FindUnit(s);

        if (unitIndex == 0)
            throw new FormatException("No amount provided");

        var (numerator, denominator) = ParseNumber(s.AsSpan(0, unitIndex));

        return new(numerator, denominator, s[unitIndex..]);
    }

    /// <summary>
    /// Multiplies amount by the unit size and rounds it to 10 fractional digits.
    /// </summary>
    public string Multiply(BigInteger unitNumerator, BigInteger unitDenominator)
    {
        const int fractionDigits = 10;

        var numerator = BigInteger.Abs(_numerator) * unitNumerator;
        var denominator = _denominator * unitDenominator;

        // Midpoint is rounded away from zero.
        var scaled = (numerator * BigInteger.Pow(10, fractionDigits) * 2 + denominator) / (denominator * 2);

        if (scaled.IsZero)
            return "0";

        var digits = scaled.ToString(CultureInfo.InvariantCulture).PadLeft(fractionDigits + 1, '0');
        var sign = _numerator.Sign < 0 ? "-" : string.Empty;
        var fraction = digits[^fractionDigits..].TrimEnd('0');

        return $"{sign}{digits[..^fractionDigits]}{(fraction.Length > 0 ? "." : string.Empty)}{fraction}";
    }

    /// <summary>
    /// Multiplies amount by the unit size and drops the fraction. Like OPA, uses floating point numbers with
    /// 64 bits of precision.
    /// </summary>
    public BigInteger MultiplyAndTruncate(ulong unit)
    {
        if (_numerator.IsZero)
            return BigInteger.Zero;

        var (mantissa, exponent) = ToFloat(BigInteger.Abs(_numerator), _denominator);
        var (total, totalExponent) = ToFloat(mantissa * unit, BigInteger.One);

        exponent += totalExponent;
        total = exponent < 0 ? total >> -exponent : total << exponent;

        return _numerator.Sign < 0 ? -total : total;
    }

    private static int FindUnit(string s)
    {
        for (var i = 0; i < s.Length; i++)
        {
            if (char.IsAsciiDigit(s[i]) || s[i] is '.' or '+' or '-')
                continue;

            if (s[i] is not ('e' or 'E') || i == s.Length - 1)
                return i;

            // It's an exponent only if followed by a number, otherwise it's a unit.
            if (!char.IsAsciiDigit(s[i + 1]) && s[i + 1] is not ('+' or '-'))
                return i;

            if (s[i + 1] is '+' or '-')
                i++;

            var length = s.AsSpan(i + 1).IndexOfAnyExceptInRange('0', '9');

            if (length < 0)
                length = s.Length - i - 1;

            if (length > MaxExponentDigits)
                throw TooLarge();
        }

        return s.Length;
    }

    private static (BigInteger Numerator, BigInteger Denominator) ParseNumber(ReadOnlySpan<char> s)
    {
        var negative = s.StartsWith("-");

        if (negative || s.StartsWith("+"))
            s = s[1..];

        var exponent = 0;
        var exponentIndex = s.IndexOfAny('e', 'E');

        if (exponentIndex >= 0)
        {
            if (!int.TryParse(s[(exponentIndex + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
                throw Malformed();

            s = s[..exponentIndex];
        }

        var pointIndex = s.IndexOf('.');
        var whole = pointIndex < 0 ? s : s[..pointIndex];
        var fraction = pointIndex < 0 ? [] : s[(pointIndex + 1)..];

        if (whole.IsEmpty && fraction.IsEmpty)
            throw Malformed();

        if (whole.ContainsAnyExceptInRange('0', '9') || fraction.ContainsAnyExceptInRange('0', '9'))
            throw Malformed();

        var allDigits = string.Concat(whole, fraction).AsSpan().TrimStart('0');
        var digits = allDigits.TrimEnd('0');

        if (digits.IsEmpty)
            return (BigInteger.Zero, BigInteger.One);

        exponent += allDigits.Length - digits.Length - fraction.Length;

        // Don't calculate huge numbers just to reject them.
        if (Math.Abs((long)exponent + digits.Length) > MaxDecimalExponent)
            throw TooLarge();

        var numerator = BigInteger.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
        var denominator = BigInteger.One;

        if (exponent < 0)
            denominator = BigInteger.Pow(10, -exponent);
        else
            numerator *= BigInteger.Pow(10, exponent);

        var (mantissa, binaryExponent) = ToFloat(numerator, denominator);

        if (Math.Abs(binaryExponent + mantissa.GetBitLength()) > MaxBinaryExponent)
            throw TooLarge();

        return (negative ? -numerator : numerator, denominator);
    }

    // Rounds a positive number to the nearest mantissa * 2^exponent, midpoint is rounded to even.
    private static (BigInteger Mantissa, int Exponent) ToFloat(BigInteger numerator, BigInteger denominator)
    {
        // Enough to have at least one extra bit.
        var shift = FloatPrecision + 1 - (int)(numerator.GetBitLength() - denominator.GetBitLength());

        if (shift < 0)
            denominator <<= -shift;
        else
            numerator <<= shift;

        var quotient = BigInteger.DivRem(numerator, denominator, out var remainder);
        var extraBits = (int)quotient.GetBitLength() - FloatPrecision;

        var mantissa = quotient >> extraBits;
        var dropped = quotient - (mantissa << extraBits);
        var order = dropped.CompareTo(BigInteger.One << (extraBits - 1));

        if (order > 0 || (order == 0 && (!remainder.IsZero || !mantissa.IsEven)))
            mantissa++;

        return (mantissa, extraBits - shift);
    }

    private static FormatException Malformed() => new("Could not parse amount to a number");

    private static FormatException TooLarge() => new("Exponent too large");
}