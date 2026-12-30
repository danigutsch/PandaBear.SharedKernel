using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Creates the steps that change the system settings of a Windows host.</summary>
internal static class WindowsSteps
{
    /// <summary>Creates the step of <c>acPower</c>.</summary>
    public static IConvergenceStep AcPower(WorkstationConfiguration configuration, WorkstationHost host)
    {
        var declaration = WorkstationSteps.Required(configuration.AcPower, "acPower");
        return new AcPowerStep(declaration, host.OpenPowerStore(declaration.MarkerKey));
    }

    /// <summary>Creates the step of <c>hyperVFirewall</c>.</summary>
    public static IConvergenceStep HyperVFirewall(WorkstationConfiguration configuration, WorkstationHost host, string distribution)
    {
        var declaration = WorkstationSteps.Required(configuration.HyperVFirewall, "hyperVFirewall");
        return host.AssignedAddresses is { } assigned
            ? new HyperVFirewallStep(declaration, distribution, host.Observer) { AssignedAddresses = assigned }
            : new HyperVFirewallStep(declaration, distribution, host.Observer);
    }

    /// <summary>Creates the step of <c>loopbackOrder</c>.</summary>
    public static IConvergenceStep LoopbackOrder(WorkstationConfiguration configuration, WorkstationHost host) =>
        new LoopbackOrderStep(WorkstationSteps.Required(configuration.LoopbackOrder, "loopbackOrder"), host.Observer);

    /// <summary>Creates the step of <c>dynamicPorts</c>.</summary>
    public static IConvergenceStep DynamicPorts(WorkstationConfiguration configuration, WorkstationHost host) =>
        new DynamicPortsStep(WorkstationSteps.Required(configuration.DynamicPorts, "dynamicPorts"), host.Observer);

    /// <summary>Creates the step of <c>tailscale</c>.</summary>
    public static IConvergenceStep Tailscale(WorkstationConfiguration configuration, WorkstationHost host) =>
        new TailscaleStep(WorkstationSteps.Required(configuration.Tailscale, "tailscale"), host.FindTailscale(), host.Observer);

    /// <summary>Creates the step of <c>fonts</c>.</summary>
    public static IConvergenceStep Fonts(WorkstationConfiguration configuration, WorkstationHost host) =>
        new FontsStep(WorkstationSteps.Required(configuration.Fonts, "fonts"), host.RequireHome(), host.OpenFonts());

    /// <summary>Creates the step of <c>wslBoot</c>.</summary>
    public static IConvergenceStep WslBoot(WorkstationConfiguration configuration, WorkstationHost host, string distribution)
    {
        var declaration = WorkstationSteps.Required(configuration.WslBoot, "wslBoot");
        return new WslBootStep(declaration, distribution, host.OpenTask(declaration.Task), host.Observer);
    }
}
