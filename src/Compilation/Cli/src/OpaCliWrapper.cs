using System.Diagnostics;
using System.Text;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using OpaDotNet.Compilation.Abstractions;

namespace OpaDotNet.Compilation.Cli;

internal class OpaCliWrapper
{
    private readonly string _opaCliPath;

    private readonly ILogger _logger;

    private readonly TimeSpan _timeout;

    public OpaCliVersion VersionInfo { get; } = new();

    private OpaCliWrapper(string opaCliPath, ILogger? logger, TimeSpan timeout)
    {
        _opaCliPath = opaCliPath;
        _logger = logger ?? NullLogger.Instance;
        _timeout = timeout;
    }

    private ProcessStartInfo CreateProcess(string command, string? args)
    {
        return new ProcessStartInfo
        {
            FileName = _opaCliPath,
            Arguments = $"{command} {args}",
            WorkingDirectory = AppContext.BaseDirectory,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,

            // opa always writes UTF-8 regardless of the console code page.
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8,
        };
    }

    private async Task<int> Run(
        ProcessStartInfo psi,
        Action<string?> writeOutput,
        Action<string?>? writeError = null,
        string? sourcePath = null,
        bool suppressLogging = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        using var process = Process.Start(psi);

        sourcePath ??= AppContext.BaseDirectory;

        if (process == null)
            throw new RegoCompilationException(sourcePath, "Failed to start compilation process");

        process.OutputDataReceived += (_, ea) =>
        {
            if (string.IsNullOrWhiteSpace(ea.Data))
                return;

            if (!suppressLogging)
                _logger.LogDebug("{Output}", ea.Data);

            writeOutput(ea.Data);
        };

        process.ErrorDataReceived += (_, ea) =>
        {
            if (string.IsNullOrWhiteSpace(ea.Data))
                return;

            _logger.LogError("{Error}", ea.Data);

            writeError?.Invoke(ea.Data);
        };

        // Subscribe before reading starts, otherwise first lines can be lost.
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        _logger.LogDebug("Running [{Cli} {Args}]", psi.FileName, psi.Arguments);

        using var timeoutCancellationToken = new CancellationTokenSource(_timeout);
        using var ct = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutCancellationToken.Token
            );

        try
        {
            await process.WaitForExitAsync(ct.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            await KillAsync(process).ConfigureAwait(false);

            cancellationToken.ThrowIfCancellationRequested();

            _logger.LogError(ex, "Failed to complete compilation within specified timeout");

            throw new RegoCompilationException(
                sourcePath,
                "Failed to complete compilation within specified timeout",
                ex
                );
        }

        return process.ExitCode;
    }

    private async Task KillAsync(Process process)
    {
        try
        {
            process.Kill(true);

            // Process can hold build artifacts until it exits.
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to stop opa cli");
        }
    }

    public async Task Build(OpaCliBuildArgs args, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Building");

        var sb = new StringBuilder();

        var code = await Run(
            CreateProcess("build", args.ToString()),
            p => sb.AppendLine(p),
            null,
            args.SourcePath,
            false,
            cancellationToken
            ).ConfigureAwait(false);

        if (code != 0)
        {
            throw new RegoCompilationException(
                args.SourcePath,
                $"Return code {code} didn't indicate success.\nOutput: {sb}"
                );
        }
    }

    public async Task<CheckResult> Check(OpaCliCheckArgs args, CancellationToken cancellationToken)
    {
        _logger.LogInformation("Checking");

        var err = new StringBuilder();

        var code = await Run(
            CreateProcess("check", args.ToString()),
            _ => { },
            p => err.AppendLine(p),
            args.SourcePath,
            false,
            cancellationToken
            ).ConfigureAwait(false);

        return new()
        {
            Success = code == 0,
            ExitCode = code,
            Output = err.ToString(),
        };
    }

    public async Task Capabilities(string outputFileName, string version, CancellationToken cancellationToken)
    {
        var sw = new StreamWriter(outputFileName);
        await using var _ = sw.ConfigureAwait(false);

        _logger.LogInformation("Writing {Version} capabilities to {File}", version, outputFileName);

        var code = await Run(
            CreateProcess("capabilities", new CliArguments().Option("--version", version).ToString()),
            p => sw.WriteLine(p),
            null,
            AppContext.BaseDirectory,
            true,
            cancellationToken
            ).ConfigureAwait(false);

        if (code != 0)
        {
            throw new RegoCompilationException(
                AppContext.BaseDirectory,
                $"Return code {code} didn't indicate success."
                );
        }
    }

    private async Task GetVersionInfo(CancellationToken cancellationToken)
    {
        var ver = new StringBuilder();

        var code = await Run(CreateProcess("version", null), p => ver.AppendLine(p), null, null, true, cancellationToken)
            .ConfigureAwait(false);

        if (code != 0)
        {
            throw new RegoCompilationException(
                AppContext.BaseDirectory,
                $"Return code {code} didn't indicate success.\nOutput: {ver}"
                );
        }

        var parts = ver.ToString().Split(["\n", "\r\n"], StringSplitOptions.RemoveEmptyEntries);

        foreach (var part in parts)
        {
            if (part.StartsWith("Version: ", StringComparison.Ordinal))
            {
                var idx = "Version: ".Length;
                VersionInfo.Version = part[idx..];
                continue;
            }

            if (part.StartsWith("Build Commit: ", StringComparison.Ordinal))
            {
                var idx = "Build Commit: ".Length;
                VersionInfo.Commit = part[idx..];
                continue;
            }

            if (part.StartsWith("Build Timestamp: ", StringComparison.Ordinal))
            {
                var idx = "Build Timestamp: ".Length;
                VersionInfo.Timestamp = part[idx..];
                continue;
            }

            if (part.StartsWith("Go Version: ", StringComparison.Ordinal))
            {
                var idx = "Go Version: ".Length;
                VersionInfo.GoVersion = part[idx..];
                continue;
            }

            if (part.StartsWith("Platform: ", StringComparison.Ordinal))
            {
                var idx = "Platform: ".Length;
                VersionInfo.Platform = part[idx..];
                continue;
            }

            if (part.StartsWith("WebAssembly: ", StringComparison.Ordinal))
            {
                var idx = "WebAssembly: ".Length;
                VersionInfo.WebAssembly = part[idx..];
            }
        }
    }

    public static async Task<OpaCliWrapper> Create(
        string opaCli = "opa",
        ILogger? logger = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = new OpaCliWrapper(opaCli, logger, timeout ?? RegoCliCompilerOptions.DefaultTimeout);
            await result.GetVersionInfo(cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (RegoCompilationException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new RegoCompilationException(AppContext.BaseDirectory, "Failed to run opa cli", ex);
        }
    }
}