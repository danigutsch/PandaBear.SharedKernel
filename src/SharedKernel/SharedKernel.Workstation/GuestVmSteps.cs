using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>The steps that create the guest of the <c>guestVm</c> section, from <see cref="Create"/>. Each needs the one before it.</summary>
public sealed class GuestVmSteps
{
    private readonly GuestRun _run;

    /// <summary>Creates the steps of a run.</summary>
    /// <param name="run">What the steps share.</param>
    internal GuestVmSteps(GuestRun run)
    {
        _run = run;
        Steps =
        [
            new GuestSourcesStep(run),
            new GuestRangeStep(run),
            new GuestVolumeStep(run),
            new GuestStorageStep(run),
            new GuestBridgeStep(run),
            new GuestFirewallStep(run),
            new GuestAccessStep(run),
            new GuestProxyStep(run),
            new GuestKeyStep(run),
            new GuestMachineStep(run),
            new GuestHostKeyStep(run),
        ];
    }

    /// <summary>Gets the steps, in the order in which they run, for one run only.</summary>
    public IReadOnlyList<IConvergenceStep> Steps { get; }

    /// <summary>Gets what the run found that the user should know.</summary>
    public IReadOnlyList<string> Notes => _run.Notes;

    /// <summary>Creates the steps for one run.</summary>
    /// <param name="steps">The configuration and the host, and whether the run may change it as root.</param>
    /// <exception cref="ArgumentNullException"><paramref name="steps"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// An apply may not elevate, the configuration has no <c>guestVm</c> section, or <c>homeFiles</c> or <c>privateFiles</c> writes a file that the guest is made from.
    /// </exception>
    public static GuestVmSteps Create(WorkstationSteps steps)
    {
        const string Name = "guestVm";
        ArgumentNullException.ThrowIfNull(steps);
        var privileged = steps.Privileged("guest-vm", accountCanRead: false);
        var declaration = WorkstationSteps.Required(steps.Configuration.GuestVm, Name);
        RootSources.Require(steps.Configuration, steps.Root, steps.Host.Home, Name, declaration.Sources);
        return new GuestVmSteps(new GuestRun(declaration, steps.Root, steps.Host, privileged));
    }
}
