using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Installs the microcode package that is declared for the processor of a physical host. A virtual machine, a container, and a processor of another vendor
/// need no change. It never removes a package.
/// </summary>
public sealed class CpuPackagesStep : IConvergenceStep
{
    /// <summary>How long the installation may run. It downloads the package and rebuilds the image of the start.</summary>
    private static readonly TimeSpan InstallLimit = TimeSpan.FromMinutes(15);

    private static readonly string[] Install =
        ["/usr/bin/apt-get", "--assume-yes", "--no-install-recommends", "--no-remove", "install", "--"];

    private readonly CpuPackagesDeclaration _declaration;
    private readonly IProcessRunner _observer;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The packages. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="observer">Runs the programs that only read, as the account.</param>
    /// <param name="privileged">
    /// Runs <c>apt-get</c>: a <see cref="SudoProcessRunner"/>, whose elevation the caller ends. Its environment needs
    /// <c>DEBIAN_FRONTEND=noninteractive</c>, because a package could otherwise ask a question that nobody answers.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public CpuPackagesStep(CpuPackagesDeclaration declaration, IProcessRunner observer, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(observer);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _observer = observer;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "cpu-packages";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (!OperatingSystem.IsLinux())
        {
            return StepObservation.Blocked("This step needs Linux.");
        }

        if (await IsVirtual(cancellationToken).ConfigureAwait(false)
            || await Vendor(cancellationToken).ConfigureAwait(false) is not { } vendor
            || !_declaration.Vendors.TryGetValue(vendor, out var package)
            || await IsInstalled(package, cancellationToken).ConfigureAwait(false))
        {
            return StepObservation.Satisfied();
        }

        SshListenerPrograms programs = new(_observer, _privileged, InstallLimit);
        return StepObservation.Changes([StepGuard.Change(
            $"install the package {package} for the processor of {vendor}",
            ChangePrivilege.Elevated,
            async token => await programs.Run([.. Install, package], token).ConfigureAwait(false))]);
    }).ConfigureAwait(false);

    private async Task<bool> IsVirtual(CancellationToken cancellationToken)
    {
        const string Program = "/usr/bin/systemd-detect-virt";
        var output = await _observer.Run(HostProgram.StartInfo(Program), null, cancellationToken).ConfigureAwait(false);
        var isNone = output.StandardOutput.Trim() == "none";

        // WHY: The program exits with 1 on a physical host, and also when it fails, but then without the word.
        return output.ExitCode == 0 || isNone ? !isNone : throw HostProgram.Failed("systemd-detect-virt", output);
    }

    private async Task<string?> Vendor(CancellationToken cancellationToken)
    {
        var lines = await File.ReadAllLinesAsync(Path.Join(SystemRoot, "proc/cpuinfo"), cancellationToken).ConfigureAwait(false);
        return lines.Select(static line => line.Split(':', 2, StringSplitOptions.TrimEntries))
            .FirstOrDefault(static parts => parts is ["vendor_id", { Length: > 0 }])?[1];
    }

    private async Task<bool> IsInstalled(string package, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo("/usr/bin/dpkg-query", "-W", "-f=${db:Status-Status}", "--", package);
        var output = await _observer.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        return output.ExitCode switch
        {
            0 => output.StandardOutput.Trim() == "installed",
            1 => false,
            _ => throw HostProgram.Failed($"dpkg-query {package}", output),
        };
    }
}
