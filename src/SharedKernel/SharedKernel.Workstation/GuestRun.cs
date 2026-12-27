using System.Net;
using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>What the steps of one run share: the guest, the host, and what the earlier steps found.</summary>
internal sealed class GuestRun
{
    private readonly List<string> _notes = [];

    /// <summary>Creates the state of a run.</summary>
    /// <param name="declaration">The guest, whose settings are valid.</param>
    /// <param name="root">The absolute root of the repository, without links in its path.</param>
    /// <param name="host">The host.</param>
    /// <param name="privileged">Runs the programs of root.</param>
    public GuestRun(GuestVmDeclaration declaration, string root, WorkstationHost host, IProcessRunner privileged)
    {
        Declaration = declaration;
        Root = root;
        Programs = new GuestPrograms(host.Observer, privileged, host.SystemRoot);
        RuntimeDirectory = host.RuntimeDirectory;
        Listeners = host.TcpListeners;
        Files = new GuestAccessFiles(declaration.Access, host.RequireHome());
        Provider = new IncusGuestProvider(declaration, declaration.Incus!, Programs, host.RuntimeDirectory);
        Patience = GuestPatience.For(declaration.Guest.FirstBootMinutes);
    }

    /// <summary>Gets the guest.</summary>
    public GuestVmDeclaration Declaration { get; }

    /// <summary>Gets the root of the repository.</summary>
    public string Root { get; }

    /// <summary>Gets what runs the programs.</summary>
    public GuestPrograms Programs { get; }

    /// <summary>Gets the private runtime directory of the account, or <see langword="null"/>.</summary>
    public string? RuntimeDirectory { get; }

    /// <summary>Gets what returns the addresses and ports on which the host accepts TCP connections.</summary>
    public Func<IReadOnlyList<IPEndPoint>> Listeners { get; }

    /// <summary>Gets the files with which the host logs in.</summary>
    public GuestAccessFiles Files { get; }

    /// <summary>Gets what runs the guest.</summary>
    public IGuestProvider Provider { get; }

    /// <summary>Gets how long the run waits for the guest.</summary>
    public GuestPatience Patience { get; init; }

    /// <summary>Gets the clock.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Gets or sets what the files of the repository say. The first step reads them.</summary>
    public GuestContent? Content { get; set; }

    /// <summary>Gets or sets the addresses, or <see langword="null"/> until the bridge exists.</summary>
    public GuestNetwork? Network { get; set; }

    /// <summary>Gets what the user should know.</summary>
    public IReadOnlyList<string> Notes => _notes;

    /// <summary>Adds a note once.</summary>
    public void Note(string note)
    {
        if (!_notes.Contains(note, StringComparer.Ordinal))
        {
            _notes.Add(note);
        }
    }

    /// <summary>Reads the routes of the host.</summary>
    /// <exception cref="InvalidOperationException">They cannot be read, so nothing says whether the bridge is safe.</exception>
    public async Task<HostRoutes> Routes(CancellationToken cancellationToken)
    {
        const string Program = "/usr/sbin/ip";
        Programs.Require(Program);
        return HostRoutes.Parse(await Programs.Read("The list of the routes", [Program, "-4", "-json", "route", "show", "table", "all"], cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Returns the plan of a step that needs the address of a bridge that does not exist yet.</summary>
    /// <param name="description">What the step does once the bridge exists.</param>
    public static StepObservation AfterBridge(string description) => StepObservation.Changes([StepGuard.Change(
        $"{description}, once the bridge has an address",
        ChangePrivilege.Elevated,
        static _ => throw new InvalidOperationException("The bridge has no address yet. Run the command again."))]);
}
