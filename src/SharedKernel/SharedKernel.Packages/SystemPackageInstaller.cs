using System.Diagnostics;
using System.Text.RegularExpressions;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// Installs one declared package with apt, snap, Flatpak, cargo-binstall, npm, Homebrew or WinGet. apt, snap and Flatpak run through
/// <c>sudo</c> from fixed system paths; the others run as the caller. cargo-binstall and npm require an exact version, and
/// Homebrew and WinGet accept none. A Homebrew package is a formula unless <see cref="PackageSetup"/> runs the installer for a
/// declaration that lists it as a cask. A checksum pin is honoured for apt only, through <see cref="AptBootstrap"/>.
/// </summary>
public sealed partial class SystemPackageInstaller : IPackageChangeExecutor
{
    private readonly IExecutableResolver _executables;
    private readonly IProcessRunner _runner;
    private readonly SudoProcessRunner _privileged;
    private readonly PackageInstallationPolicy _policy;
    private readonly string _workingDirectory;
    private readonly AptDownloadInstall? _downloads;

    /// <summary>Creates an installer for this host.</summary>
    /// <param name="executables">Finds <c>cargo-binstall</c>, <c>npm</c>, <c>brew</c> and <c>winget</c> and returns their absolute paths.</param>
    /// <param name="runner">Runs the installing programs. Installations take long, so do not pass a runner with a short time limit.</param>
    /// <param name="policy">The consumer's installation choices.</param>
    /// <param name="workingDirectory">
    /// The absolute directory the programs start in, such as the home directory, so configuration files in the caller's
    /// directory do not change what is installed.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is not an absolute path.</exception>
    public SystemPackageInstaller(IExecutableResolver executables, IProcessRunner runner, PackageInstallationPolicy policy, string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(executables);
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(policy);
        _workingDirectory = PackageReaderSupport.RequireAbsolute(workingDirectory, nameof(workingDirectory));
        _executables = executables;
        _runner = runner;
        _privileged = PackageElevation.Create(runner);
        _policy = policy;
    }

    /// <summary>
    /// Creates an installer that satisfies apt packages from pinned files where one is declared, and that elevates through
    /// <paramref name="privileged"/>, so <paramref name="runner"/> can replace programs without reaching an elevated one.
    /// </summary>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="workingDirectory"/> is not an absolute path.</exception>
    internal SystemPackageInstaller(
        IExecutableResolver executables, IProcessRunner runner, PackageInstallationPolicy policy, string workingDirectory, AptDownloadInstall downloads, SudoProcessRunner privileged)
        : this(executables, runner, policy, workingDirectory)
    {
        _downloads = downloads;
        _privileged = privileged;
    }

    /// <summary>Gets the Homebrew packages that are casks.</summary>
    internal IReadOnlyList<string> Casks { get; init; } = [];

    /// <summary>Says which privilege <see cref="Apply"/> needs for a change, or that it refuses it. It runs nothing.</summary>
    /// <param name="manager">The manager that owns the package.</param>
    /// <param name="change">The proposed change.</param>
    /// <returns>The classification, for <see cref="PackageApplyPorts"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
    public static PackageChangePrivilege Classify(PackageManagerKind manager, PackageChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var requirement = change.Requirement;
        var name = requirement.Name.Value;
        var version = requirement.Version?.Value;
        if (manager == PackageManagerKind.Apt)
        {
            return SupportedApt(name, version) ? PackageChangePrivilege.Elevated : PackageChangePrivilege.Unsupported;
        }

        if (requirement.Pin is not null)
        {
            return PackageChangePrivilege.Unsupported;
        }

        if (manager is PackageManagerKind.Snap or PackageManagerKind.Flatpak)
        {
            var pattern = manager == PackageManagerKind.Snap ? SystemName() : ApplicationId();
            return version is null && pattern.IsMatch(name) ? PackageChangePrivilege.Elevated : PackageChangePrivilege.Unsupported;
        }

        return SupportedUnprivileged(manager, name, version) ? PackageChangePrivilege.Unprivileged : PackageChangePrivilege.Unsupported;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="change"/> is <see langword="null"/>.</exception>
    public async Task<Result> Apply(PackageManagerKind manager, PackageChange change, CancellationToken cancellationToken)
    {
        if (Classify(manager, change) == PackageChangePrivilege.Unsupported)
        {
            return Result.Error("The requested installation method, version or pin is unsupported.");
        }

        var name = change.Requirement.Name.Value;
        var version = change.Requirement.Version?.Value;
        return manager switch
        {
            PackageManagerKind.Apt => await InstallApt(change.Requirement, cancellationToken).ConfigureAwait(false),
            PackageManagerKind.Snap => await Elevated("/usr/bin/snap", ["install", name], cancellationToken).ConfigureAwait(false),
            PackageManagerKind.Flatpak => await Elevated(
                "/usr/bin/flatpak", ["install", "--system", "--noninteractive", _policy.FlatpakRemote, name], cancellationToken).ConfigureAwait(false),
            PackageManagerKind.Cargo => await Unprivileged(
                "cargo-binstall", ["-y", "--disable-strategies", "compile", "--maximum-resolution-timeout", "60", $"{name}@{version}"], cancellationToken).ConfigureAwait(false),
            PackageManagerKind.Brew => await Unprivileged(
                "brew", ["install", Casks.Contains(name, StringComparer.Ordinal) ? "--cask" : "--formula", name], cancellationToken).ConfigureAwait(false),
            PackageManagerKind.Winget => await Unprivileged(
                "winget",
                [
                    "install", "--id", name, "--exact", "--source", WingetPackageReader.Source, "--no-upgrade", "--silent", "--disable-interactivity",
                    "--accept-package-agreements", "--accept-source-agreements",
                ],
                cancellationToken).ConfigureAwait(false),
            _ => await Unprivileged("npm", ["install", "--global", "--", $"{name}@{version}"], cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>Whether <paramref name="name"/> is a formula or cask name without a tap, which can never be read as an option.</summary>
    internal static bool ValidHomebrewName(string name) => HomebrewName().IsMatch(name);

    private static bool SupportedUnprivileged(PackageManagerKind manager, string name, string? version) => manager switch
    {
        PackageManagerKind.Cargo => Exact(version) && CrateName().IsMatch(name),
        PackageManagerKind.Npm => Exact(version) && RegistryName().IsMatch(name),
        PackageManagerKind.Brew => version is null && ValidHomebrewName(name),
        PackageManagerKind.Winget => version is null && WingetIdentifier().IsMatch(name),
        _ => false,
    };

    private static bool SupportedApt(string name, string? version) => version is null
        ? SystemName().IsMatch(name)
        : AptNativeNames.ValidDeclaration(name) && SystemName().IsMatch(name.Split(':')[0]) && AptBootstrap.ValidVersion(version);

    private static bool Exact(string? version) => version is not null && ExactVersion().IsMatch(version);

    private async Task<Result> InstallApt(PackageRequirement requirement, CancellationToken cancellationToken)
    {
        if (_downloads?.Provides(requirement) == true)
        {
            return await _downloads.Install(requirement, _runner, _privileged, cancellationToken).ConfigureAwait(false);
        }

        if (requirement.Version is not null)
        {
            var bootstrap = new AptBootstrap(_runner, _privileged);
            return await bootstrap.Apply(PackageSet.Create([requirement]).Value, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        // WHY: apt-get reads an unknown name that holds '.' or '+' as a pattern, so the exact package must exist first.
        var name = requirement.Name.Value;
        var shown = await AptBootstrap.Command(_runner, "apt-cache", ["--no-all-versions", "show", "--", name], cancellationToken).ConfigureAwait(false);
        if (shown.IsFailure)
        {
            return shown.ToResult();
        }

        if (!shown.Value.Split('\n').Contains("Package: " + name, StringComparer.Ordinal))
        {
            return Result.Error($"The apt sources offer no package named exactly {name}.");
        }

        string[] options = _policy.AptWithoutRecommends.Contains(requirement.Name)
            ? ["--no-remove", "--no-install-recommends"]
            : ["--no-remove"];
        return await Elevated("/usr/bin/apt-get", [.. options, "-y", "install", "--", name], cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> Elevated(string executable, string[] arguments, CancellationToken cancellationToken) =>
        await Start(_privileged, executable, arguments, cancellationToken).ConfigureAwait(false);

    private async Task<Result> Unprivileged(string command, string[] arguments, CancellationToken cancellationToken) =>
        _executables.Find(command) is { } executable
            ? await Start(_runner, executable, arguments, cancellationToken).ConfigureAwait(false)
            : Result.Unavailable($"{command} is required for installation.");

    // The streams stay attached to the caller, so progress shows and sudo can ask for a password.
    private async Task<Result> Start(IProcessRunner runner, string executable, string[] arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = _workingDirectory };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        ProcessEnvironment.RemoveForgeTokens(start);

        var output = await runner.Run(start, null, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0 ? Result.Ok() : Result.Error($"{executable} exited with {output.ExitCode}.");
    }

    [GeneratedRegex(@"\A[a-z0-9](?:[a-z0-9.+-]*(?:[a-z0-9]|\+\+))?\z")]
    private static partial Regex SystemName();

    [GeneratedRegex(@"\A[A-Za-z][A-Za-z0-9_]*(?:\.[A-Za-z][A-Za-z0-9_-]*){2,}\z")]
    private static partial Regex ApplicationId();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_-]*\z")]
    private static partial Regex CrateName();

    [GeneratedRegex(@"\A(?:@[a-z0-9][a-z0-9._-]*/)?[a-z0-9][a-z0-9._-]*\z")]
    private static partial Regex RegistryName();

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._+-]*(?:@[a-z0-9][a-z0-9._-]*)?\z")]
    private static partial Regex HomebrewName();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_+-]*(?:\.[A-Za-z0-9_+-]+)+\z")]
    private static partial Regex WingetIdentifier();

    [GeneratedRegex(@"\A[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?\z")]
    private static partial Regex ExactVersion();
}
