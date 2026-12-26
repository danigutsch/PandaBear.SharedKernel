namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>One task in memory, which gets trusted access rules when it is registered.</summary>
internal sealed class FakeTaskStore : ITaskStore
{
    /// <summary>Gets or sets the registered task.</summary>
    public RegisteredTask? Task { get; set; }

    /// <summary>Gets or sets whether a registration fails.</summary>
    public bool Rejects { get; set; }

    /// <summary>Gets or sets whether a registration has no effect.</summary>
    public bool Ignores { get; set; }

    /// <summary>Gets whether each registration was an update.</summary>
    public List<bool> Registrations { get; } = [];

    /// <inheritdoc />
    public Task<RegisteredTask?> Read(CancellationToken cancellationToken) => System.Threading.Tasks.Task.FromResult(Task);

    /// <inheritdoc />
    public Task Register(string xml, bool update, CancellationToken cancellationToken)
    {
        if (Rejects)
        {
            throw new InvalidOperationException("synthetic registration failure");
        }

        Registrations.Add(update);
        Task = Ignores ? Task : new RegisteredTask(xml, true, true);
        return System.Threading.Tasks.Task.CompletedTask;
    }
}
