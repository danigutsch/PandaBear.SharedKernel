using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Runs <c>virsh</c> on one connection.</summary>
/// <param name="connection">The connection.</param>
/// <param name="privileged">Runs <c>virsh</c>, for a change with administrator rights.</param>
internal sealed class LibvirtClient(string connection, IProcessRunner privileged)
{
    /// <summary>The path of <c>virsh</c>.</summary>
    public const string Program = "/usr/bin/virsh";

    /// <summary>Runs a read-only query and returns its lines.</summary>
    /// <exception cref="InvalidOperationException">The query failed.</exception>
    public async Task<string[]> Query(CancellationToken cancellationToken, params string[] arguments) =>
        HostProgram.Lines(await Run(["--readonly", .. arguments], arguments[0], cancellationToken).ConfigureAwait(false));

    /// <summary>Changes a network.</summary>
    /// <exception cref="InvalidOperationException">The change failed.</exception>
    public async Task Change(CancellationToken cancellationToken, params string[] arguments) =>
        await Run(arguments, arguments[0], cancellationToken).ConfigureAwait(false);

    private async Task<string> Run(string[] arguments, string action, CancellationToken cancellationToken) => await HostProgram.Output(
        privileged, HostProgram.StartInfo(Program, ["--connect", connection, .. arguments]), $"virsh {action}", cancellationToken).ConfigureAwait(false);
}
