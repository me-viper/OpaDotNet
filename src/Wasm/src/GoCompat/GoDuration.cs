using System.Globalization;
using System.Text.RegularExpressions;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Port of Go <c>time.ParseDuration</c> with OPA specific units: days, weeks and years.
/// </summary>
internal static partial class GoDuration
{
    private const ulong MaxNs = 1UL << 63;

    [GeneratedRegex(@"\A(?<sign>[-+]?)(?:(?<digits>[0-9.]+)(?<unit>ms|us|µs|ns|[a-z]))+\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExtendedDurationRegex();

    /// <summary>
    /// Parses duration and returns its length in nanoseconds.
    /// </summary>
    /// <exception cref="FormatException">Duration is malformed or out of range.</exception>
    public static long ParseNs(string duration)
        => ParseStandard(duration.AsSpan().ContainsAny('d', 'w', 'y') ? RewriteExtendedUnits(duration) : duration);

    // Like OPA, replaces extended units with hours.
    private static string RewriteExtendedUnits(string duration)
    {
        var match = ExtendedDurationRegex().Match(duration);

        if (!match.Success)
            throw Invalid(duration);

        var digits = match.Groups["digits"].Captures;
        var units = match.Groups["unit"].Captures;
        var result = match.Groups["sign"].Value;

        for (var i = 0; i < digits.Count; i++)
        {
            var hours = units[i].Value switch
            {
                "d" => 24,
                "w" => 7 * 24,
                "y" => 365 * 24,
                _ => 0,
            };

            if (hours == 0)
            {
                result += digits[i].Value + units[i].Value;
                continue;
            }

            if (!double.TryParse(digits[i].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
                throw Invalid(duration);

            // Decimal is never formatted with an exponent.
            var text = (amount * hours).ToString("R", CultureInfo.InvariantCulture);

            if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var total))
                throw Invalid(duration);

            result += total.ToString(CultureInfo.InvariantCulture) + "h";
        }

        return result;
    }

    private static long ParseStandard(string duration)
    {
        var s = duration.AsSpan();
        var negative = s.StartsWith("-");

        if (negative || s.StartsWith("+"))
            s = s[1..];

        if (s is "0")
            return 0;

        if (s.IsEmpty)
            throw Invalid(duration);

        ulong total = 0;

        while (!s.IsEmpty)
        {
            var whole = TakeDigits(ref s);
            var fraction = ReadOnlySpan<char>.Empty;

            if (s.StartsWith("."))
            {
                s = s[1..];
                fraction = TakeDigits(ref s);
            }

            if (whole.IsEmpty && fraction.IsEmpty)
                throw Invalid(duration);

            var unitEnd = s.IndexOfAny(".0123456789");
            var unit = GetUnit(unitEnd < 0 ? s : s[..unitEnd]) ?? throw Invalid(duration);
            s = unitEnd < 0 ? [] : s[unitEnd..];

            ulong value = 0;

            if (!whole.IsEmpty && !ulong.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out value))
                throw Invalid(duration);

            if (value > MaxNs / unit)
                throw Invalid(duration);

            // Neither of the sums can overflow: every addend is at most 2^63 and the last one is less than an hour.
            value = value * unit + ScaleFraction(fraction, unit);

            if (value > MaxNs || total > MaxNs - value)
                throw Invalid(duration);

            total += value;
        }

        if (negative)
            return unchecked(-(long)total);

        return total < MaxNs ? (long)total : throw Invalid(duration);
    }

    private static ReadOnlySpan<char> TakeDigits(scoped ref ReadOnlySpan<char> s)
    {
        var end = s.IndexOfAnyExceptInRange('0', '9');
        var result = end < 0 ? s : s[..end];
        s = s[result.Length..];

        return result;
    }

    private static ulong ScaleFraction(ReadOnlySpan<char> digits, ulong unit)
    {
        ulong fraction = 0;
        var scale = 1d;

        foreach (var digit in digits)
        {
            // The rest of digits is insignificant.
            if (fraction > long.MaxValue / 10)
                break;

            fraction = fraction * 10 + (ulong)(digit - '0');
            scale *= 10;
        }

        return (ulong)(fraction * (unit / scale));
    }

    private static ulong? GetUnit(ReadOnlySpan<char> unit) => unit switch
    {
        "ns" => 1,
        "us" or "\u00b5s" or "\u03bcs" => 1_000,
        "ms" => 1_000_000,
        "s" => 1_000_000_000,
        "m" => 60_000_000_000,
        "h" => 3_600_000_000_000,
        _ => null,
    };

    private static FormatException Invalid(string duration) => new($"Invalid duration '{duration}'");
}