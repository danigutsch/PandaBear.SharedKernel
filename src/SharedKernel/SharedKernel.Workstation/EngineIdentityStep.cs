using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// Installs the certificate and the private key of one end of the engine connection for the account that runs it. On Linux the files are
/// in <c>~/.config/sharedkernel-workstation/engine</c> with the modes 0700 and 0600, on Windows in <c>SharedKernel.Workstation\engine</c>
/// below the local application data, where only the account has access. All files are replaced together.
/// </summary>
public sealed class EngineIdentityStep : IConvergenceStep
{
    private readonly EngineIdentity _identity;
    private readonly string _root;

    /// <summary>Creates the step.</summary>
    /// <param name="identity">The identity.</param>
    /// <param name="root">The home directory of the account for the server, or its local application data for the client.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public EngineIdentityStep(EngineIdentity identity, string root)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(root);
        _identity = identity;
        _root = root;
    }

    /// <inheritdoc />
    public string Name => "engine-identity";

    /// <summary>Gets what creates the store, which only a test changes.</summary>
    internal Func<EngineRole, string, EngineIdentityStore> OpenStore { get; init; } = static (role, root) => new EngineIdentityStore(role, root);

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(() =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = OpenStore(_identity.Role, _root);
        using var lease = store.Acquire(create: false);
        return Task.FromResult(store.IsInstalled(_identity)
            ? StepObservation.Satisfied()
            : StepObservation.Changes([StepGuard.Change(Description(store), ChangePrivilege.Unprivileged, Install)]));
    }).ConfigureAwait(false);

    private string Description(EngineIdentityStore store) => $"install the engine identity in {store.Active}"
        + (_identity.Role == EngineRole.Server ? "; a running engine keeps the previous one until engine apply restarts it" : string.Empty);

    private Task Install(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var store = OpenStore(_identity.Role, _root);
        using var lease = store.Acquire(create: true);
        store.Install(_identity);
        return Task.CompletedTask;
    }
}
