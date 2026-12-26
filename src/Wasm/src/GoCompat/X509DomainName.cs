namespace OpaDotNet.Wasm.GoCompat;

/// <summary>
/// Validation of names used in certificate extensions.
/// </summary>
internal static class X509DomainName
{
    /// <summary>
    /// Port of Go's <c>domainNameValid</c>.
    /// </summary>
    public static bool IsValid(string name, bool isConstraint)
    {
        if (name.Length == 0)
            return true;

        if (isConstraint && name.Length > 1 && name[0] == '.')
            name = name[1..];

        return !name.AsSpan().ContainsAnyExceptInRange('!', '~') && name.Split('.').All(p => p.Length > 0);
    }

    /// <summary>
    /// Port of Go's <c>parseRFC2821Mailbox</c>.
    /// </summary>
    public static bool IsValidMailbox(string mailbox)
    {
        var localLength = mailbox.StartsWith('"') ? GetQuotedLength(mailbox) : GetAtomLength(mailbox);

        if (localLength <= 0 || localLength >= mailbox.Length || mailbox[localLength] != '@')
            return false;

        var domain = mailbox[(localLength + 1)..];
        return !domain.Contains('@') && IsValid(domain, false);
    }

    private static int GetQuotedLength(string value)
    {
        for (var i = 1; i < value.Length; i++)
        {
            switch (value[i])
            {
                case '"':
                    return i + 1;

                case '\\':
                    i++;

                    if (i == value.Length || value[i] is '\0' or '\n' or '\r')
                        return -1;

                    break;

                case '\0' or '\t' or '\n' or '\r':
                    return -1;
            }
        }

        return -1;
    }

    private static int GetAtomLength(string value)
    {
        var local = new List<char>();
        var i = 0;

        for (; i < value.Length; i++)
        {
            if (value[i] == '\\')
            {
                i++;

                if (i == value.Length)
                    return -1;
            }
            else if (!char.IsAsciiLetterOrDigit(value[i]) && !"!#$%&'*+-/=?^_`{|}~.".Contains(value[i]))
                break;

            local.Add(value[i]);
        }

        if (local.Count == 0 || local[0] == '.' || local[^1] == '.')
            return -1;

        for (var j = 1; j < local.Count; j++)
        {
            if (local[j] == '.' && local[j - 1] == '.')
                return -1;
        }

        return i;
    }
}