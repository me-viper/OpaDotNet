using System.Text;

namespace OpaDotNet.Compilation.Cli;

/// <summary>
/// Builds command line understood by <see cref="System.Diagnostics.ProcessStartInfo.Arguments"/>.
/// </summary>
/// <remarks>
/// <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList"/> can't be used because
/// <see cref="RegoCliCompilerOptions.ExtraArguments"/> is a raw string.
/// </remarks>
internal sealed class CliArguments
{
    private readonly StringBuilder _result = new();

    /// <summary>
    /// Appends text as is.
    /// </summary>
    public CliArguments Raw(string value)
    {
        if (_result.Length > 0)
            _result.Append(' ');

        _result.Append(value);
        return this;
    }

    public CliArguments Value(string value) => Raw(Quote(value));

    public CliArguments Option(string name, string value) => Raw(name).Value(value);

    private static string Quote(string value)
    {
        var result = new StringBuilder("\"");
        var backslashes = 0;

        foreach (var c in value)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }

            // Backslashes are special only if they are followed by a quote.
            result.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
            result.Append(c);
            backslashes = 0;
        }

        return result.Append('\\', backslashes * 2).Append('"').ToString();
    }

    public override string ToString() => _result.ToString();
}