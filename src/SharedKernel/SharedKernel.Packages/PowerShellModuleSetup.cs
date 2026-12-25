using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// Installs the declared PowerShell modules for the account. The scripts are fixed text: every declared value is a separate
/// argument that the script reads from <c>$args</c>, which needs PowerShell 7.4 or later.
/// </summary>
/// <param name="modules">The declared modules.</param>
/// <param name="programs">Finds <c>pwsh</c>.</param>
/// <param name="observer">Runs the read-only script.</param>
/// <param name="installer">Runs the installing script.</param>
/// <param name="homeDirectory">The absolute directory that PowerShell starts in.</param>
internal sealed class PowerShellModuleSetup(
    IReadOnlyList<PowerShellModule> modules, IExecutableResolver programs, IProcessRunner observer, IProcessRunner installer, string homeDirectory)
{
    /// <summary>The name of the PowerShell program.</summary>
    public const string Program = "pwsh";

    private const string ReadVersions = "(Get-Module -ListAvailable -Name $args[0] -ErrorAction Stop).Version -join [Environment]::NewLine";
    private const string Install =
        "Install-PSResource -Name $args[0] -Version $args[1] -Repository $args[2] -Scope CurrentUser -TrustRepository -Quiet -ErrorAction Stop";

    /// <summary>Lists the modules without an installed version from their minimum.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (modules.Count == 0)
        {
            return SetupObservation.Nothing;
        }

        if (programs.Find(Program) is not { } pwsh)
        {
            return SetupObservation.Unknown($"pwsh was not found on PATH; these modules await it: {string.Join(", ", modules.Select(static module => module.Name))}.");
        }

        List<SetupStep> steps = [];
        List<string> problems = [];
        foreach (var module in modules)
        {
            var satisfied = await IsSatisfied(pwsh, module, cancellationToken).ConfigureAwait(false);
            if (satisfied.IsFailure)
            {
                problems.Add(satisfied.ErrorDetails.Detail);
            }
            else if (!satisfied.Value)
            {
                steps.Add(new SetupStep(
                    $"install the PowerShell module {module.Name} {module.MinimumVersion} or later from {module.Repository}",
                    PackageChangePrivilege.Unprivileged,
                    async token =>
                    {
                        var (_, failure) = await Run(
                            installer, pwsh, Install, [module.Name, $"[{module.MinimumVersion},)", module.Repository], token).ConfigureAwait(false);
                        return failure is null ? Result.Ok() : Result.Error(failure);
                    }));
            }
        }

        return new SetupObservation(steps, problems);
    }

    /// <summary>Reads a version, in which a missing part equals zero, or returns <see langword="null"/>.</summary>
    public static Version? ParseVersion(string text) => Version.TryParse(text, out var version)
        ? new Version(version.Major, version.Minor, Math.Max(version.Build, 0), Math.Max(version.Revision, 0))
        : null;

    private async Task<Result<bool>> IsSatisfied(string pwsh, PowerShellModule module, CancellationToken cancellationToken)
    {
        var (output, failure) = await Run(observer, pwsh, ReadVersions, [module.Name], cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return Result.Error<bool>(failure);
        }

        var minimum = ParseVersion(module.MinimumVersion);
        Version?[] installed = [.. output!.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(ParseVersion)];
        return installed.Contains(null)
            ? Result.Error<bool>($"pwsh printed a version of {module.Name} that cannot be read.")
            : Result.Ok(installed.Any(version => version >= minimum));
    }

    private async Task<(ProcessOutput? Output, string? Failure)> Run(
        IProcessRunner runner, string pwsh, string script, string[] values, CancellationToken cancellationToken)
    {
        var cache = Directory.CreateTempSubdirectory("sharedkernel-packages-");
        try
        {
            var start = PackageReaderSupport.CreateStartInfo(pwsh, ["-NoLogo", "-NoProfile", "-NonInteractive", "-CommandWithArgs", script, .. values]);
            start.WorkingDirectory = homeDirectory;
            start.Environment["XDG_CACHE_HOME"] = cache.FullName;
            return await PackageReaderSupport.Run(runner, start, Program, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            cache.Delete(recursive: true);
        }
    }
}
