using System.Text;

namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Shell file name patterns as implemented by Go <c>filepath.Match</c> on Unix.
/// </summary>
internal static class GoGlob
{
    /// <summary>
    /// Checks if the whole <paramref name="name"/> matches the pattern. Malformed patterns don't match anything.
    /// </summary>
    public static bool IsMatch(string pattern, string name)
    {
        var glob = pattern.EnumerateRunes().ToArray();
        var text = name.EnumerateRunes().ToArray();

        var p = 0;
        var n = 0;
        var starPattern = -1;
        var starText = 0;

        while (true)
        {
            if (p < glob.Length && glob[p].Value == '*')
            {
                starPattern = ++p;
                starText = n;
                continue;
            }

            if (p == glob.Length && n == text.Length)
                return true;

            if (p < glob.Length && n < text.Length && TryMatchOne(glob, ref p, text[n]))
            {
                n++;
                continue;
            }

            // Let the last star consume one more character. Stars don't match path separators.
            if (starPattern < 0 || starText >= text.Length || text[starText].Value == '/')
                return false;

            n = ++starText;
            p = starPattern;
        }
    }

    private static bool TryMatchOne(Rune[] glob, ref int p, Rune c)
    {
        switch (glob[p].Value)
        {
            case '?':
                p++;
                return c.Value != '/';

            case '[':
                p++;
                return TryMatchClass(glob, ref p, c);

            case '\\':
                p++;
                return p < glob.Length && glob[p++] == c;

            default:
                return glob[p++] == c;
        }
    }

    private static bool TryMatchClass(Rune[] glob, ref int p, Rune c)
    {
        var negated = p < glob.Length && glob[p].Value == '^';

        if (negated)
            p++;

        var matched = false;

        for (var first = true;; first = false)
        {
            if (!first && p < glob.Length && glob[p].Value == ']')
            {
                p++;
                return matched != negated;
            }

            if (!TryReadClassChar(glob, ref p, out var lo))
                return false;

            var hi = lo;

            if (p < glob.Length && glob[p].Value == '-')
            {
                p++;

                if (!TryReadClassChar(glob, ref p, out hi))
                    return false;
            }

            matched |= lo <= c && c <= hi;
        }
    }

    private static bool TryReadClassChar(Rune[] glob, ref int p, out Rune result)
    {
        result = default;

        if (p >= glob.Length || glob[p].Value is '-' or ']')
            return false;

        if (glob[p].Value == '\\' && ++p >= glob.Length)
            return false;

        result = glob[p++];
        return true;
    }
}