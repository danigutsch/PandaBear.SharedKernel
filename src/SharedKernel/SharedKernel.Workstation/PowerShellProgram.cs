using System.Diagnostics;
using System.Text;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Asks PowerShell 7 where the profile of the user is and how it reads a script. It runs no profile and no script of the user.</summary>
/// <param name="home">The home directory.</param>
internal sealed class PowerShellProgram(string home)
{
    private const int MaxOutputBytes = 128 * 1024;
    private const int MaxErrorBytes = 64 * 1024;
    private const string Unknown = "PowerShell gave an answer about the installed profile that is not known.";

    private const string AskProfile = """
        $env:PSModulePath = "$PSHOME/Modules"
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        [Console]::Write($PROFILE.CurrentUserCurrentHost)
        """;

    // WHY: The script of the user arrives as data on standard input. Only the parser reads it. PowerShell looks for the module of a command
    // among those of the user first, so the path names only its own modules before the first command.
    private const string AskSyntax = """
        $env:PSModulePath = "$PSHOME/Modules"
        $ErrorActionPreference = 'Stop'
        [Console]::InputEncoding = [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $query = ConvertFrom-Json -InputObject ([Console]::In.ReadToEnd())
        $errors = $tokens = $null
        $tree = [System.Management.Automation.Language.Parser]::ParseInput($query.text, [ref]$tokens, [ref]$errors)
        if ($errors.Count -or -not $tree.EndBlock.Unnamed) { exit 2 }
        $members = @(@($tree.ParamBlock) + @($tree.UsingStatements) + @($tree.EndBlock.Statements) | Where-Object { $_ })
        $comments = @(foreach ($token in $tokens) {
            $start = $token.Extent.StartOffset
            if ($token.Kind -ne 'Comment' -or $start -notin $query.offsets) { continue }
            if (-not @($members | Where-Object { $_.Extent.StartOffset -le $start -and $_.Extent.EndOffset -gt $start }).Count) { $start }
        })
        $stop = $null
        $sources = [Collections.Generic.HashSet[int]]::new()
        foreach ($statement in $tree.EndBlock.Statements) {
            if ($statement.GetType().Name -in 'ReturnStatementAst', 'ThrowStatementAst', 'ExitStatementAst') {
                $stop = $statement.Extent.StartOffset
                break
            }
            if ($statement -isnot [System.Management.Automation.Language.PipelineAst] -or $statement.PipelineElements.Count -ne 1) { continue }
            $command = $statement.PipelineElements[0]
            if ($command -isnot [System.Management.Automation.Language.CommandAst] -or $command.InvocationOperator -ne 'Dot' -or $command.CommandElements.Count -ne 1) { continue }
            if ($command.CommandElements[0] -isnot [System.Management.Automation.Language.StringConstantExpressionAst]) { continue }
            $path = $command.CommandElements[0].Value
            if ($IsWindows) { $path = $path.Replace('\', '/') }
            $comparer = if ($IsLinux) { [StringComparer]::Ordinal } else { [StringComparer]::OrdinalIgnoreCase }
            for ($i = 0; $i -lt $query.paths.Count; $i++) {
                if ($comparer.Equals($path, $query.paths[$i])) { $null = $sources.Add($i) }
            }
        }
        [Console]::Write((ConvertTo-Json -Compress -InputObject @{ comments = $comments; sources = @($sources); stop = $stop }))
        """;

    /// <summary>Gets the absolute path of <c>pwsh</c>, or <see langword="null"/> when it is not installed.</summary>
    public string? Executable { get; init; } = PathExecutableResolver.Default.Find("pwsh");

    /// <summary>Gets the longest that PowerShell may run for one question.</summary>
    public TimeSpan Limit { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Returns the path of the profile that the console of PowerShell runs for the user.</summary>
    /// <exception cref="InvalidOperationException">PowerShell failed.</exception>
    public async Task<string> Profile(CancellationToken cancellationToken) => Encoding.UTF8.GetString(
        await Run(AskProfile, default, "PowerShell could not name the profile of the user.", cancellationToken).ConfigureAwait(false));

    /// <summary>Returns how PowerShell reads a script.</summary>
    /// <exception cref="InvalidOperationException">The script has a syntax error or named blocks.</exception>
    public async Task<PowerShellSyntax> Read(PowerShellQuery query, CancellationToken cancellationToken)
    {
        var answer = await Run(
            AskSyntax,
            JsonSerializer.SerializeToUtf8Bytes(query, WorkstationJsonContext.Default.PowerShellQuery),
            "PowerShell could not parse the installed profile, or it has named blocks such as begin. Correct it first.",
            cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize(answer, WorkstationJsonContext.Default.PowerShellSyntax) ?? throw new InvalidOperationException(Unknown);
        }
        catch (JsonException)
        {
            // WHY: The message of the serializer can quote the answer, which comes from the profile.
            throw new InvalidOperationException(Unknown);
        }
    }

    /// <summary>Runs a script. PowerShell writes caches when it starts, and a plan must leave the home directory unchanged.</summary>
    private async Task<byte[]> Run(string script, ReadOnlyMemory<byte> input, string failure, CancellationToken cancellationToken) =>
        await ScratchDirectory.Default.Use(async cache =>
        {
            var result = await new BoundedProcessRunner(Limit).Capture(Start(script, cache), input, MaxOutputBytes, MaxErrorBytes, cancellationToken).ConfigureAwait(false);
            return result.ExitCode == 0 ? result.StandardOutput.ToArray() : throw new InvalidOperationException(failure);
        }).ConfigureAwait(false);

    private ProcessStartInfo Start(string script, string cache)
    {
        ProcessStartInfo start = new(Executable!, ["-NoLogo", "-NoProfile", "-NonInteractive", "-Command", script])
        {
            CreateNoWindow = true,
            WorkingDirectory = Path.GetPathRoot(home)!,
        };
        var runtime = start.Environment.TryGetValue("DOTNET_ROOT", out var root) ? root : null;
        start.Environment.Clear();
        foreach (var (name, value) in OperatingSystem.IsWindows() ? PowerShellEnvironment.Current().Variables(cache) : UnixVariables(cache))
        {
            start.Environment[name] = value;
        }

        if (runtime is not null)
        {
            // WHY: PowerShell that is installed as a .NET tool can need it to find its runtime. It is the only variable of the caller, and it
            // gives the caller no more power, because the PATH of the caller already chooses the program that starts here.
            start.Environment["DOTNET_ROOT"] = runtime;
        }

        start.Environment["POWERSHELL_TELEMETRY_OPTOUT"] = "1";
        start.Environment["POWERSHELL_UPDATECHECK"] = "Off";
        return start;
    }

    private Dictionary<string, string> UnixVariables(string cache) => new()
    {
        ["HOME"] = home,
        ["PATH"] = "/usr/bin:/bin",
        ["XDG_CACHE_HOME"] = cache,
        ["XDG_DATA_HOME"] = cache,
    };
}
