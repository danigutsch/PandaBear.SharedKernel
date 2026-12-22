using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.IntegrationTesting;

/// <summary>
/// Lets one <see cref="AspireTestApplication"/> at a time run Aspire's coordinated .NET build. Aspire 17 builds the .NET project
/// resources of an AppHost before it launches them, through hidden build resources named <c>__dotnet-project-build</c> or
/// <c>__dotnet-project-build-N</c>, into each project's own bin and obj folders. It runs the builds of one AppHost one group after
/// another, but not those of two AppHosts, so two applications that start at once over stale outputs can write the same file and fail
/// with <c>MSB4018</c>. An application started with a gate waits for it before it starts, and passes it on as soon as every build resource
/// has finished, failed, or the start ended; the rest of each start runs concurrently. Applications started without a gate do not wait.
/// </summary>
/// <remarks>
/// <see href="https://aspire.dev/integrations/frameworks/dotnet/dotnet-host/#coordinated-builds-and-restore">Coordinated builds and
/// restore</see> describes the build. The gate orders the applications of one process; it does not order separate processes.
/// </remarks>
public sealed class CoordinatedBuildGate
{
    /// <summary>The name of the build resource of the first build group; later groups add <c>-</c> and their number.</summary>
    internal const string BuildResourceName = "__dotnet-project-build";

    private Task _turn = Task.CompletedTask;

    /// <summary>Gets the gate every application of the process shares.</summary>
    public static CoordinatedBuildGate Shared { get; } = new();

    /// <summary>Tells whether a resource is one of Aspire's coordinated build resources.</summary>
    /// <param name="resource">The resource.</param>
    /// <returns><see langword="true"/> for a coordinated build resource.</returns>
    internal static bool IsBuild(IResource resource) =>
        resource is ExecutableResource
        && (string.Equals(resource.Name, BuildResourceName, StringComparison.Ordinal)
            || resource.Name.StartsWith(BuildResourceName + "-", StringComparison.Ordinal));

    /// <summary>Tells whether a build resource has ended: it exited, finished or failed to start.</summary>
    /// <param name="snapshot">The build resource's state.</param>
    /// <returns><see langword="true"/> when the build has ended.</returns>
    internal static bool HasEnded(CustomResourceSnapshot snapshot) =>
        KnownResourceStates.TerminalStates.Contains(snapshot.State?.Text);

    /// <summary>Waits for the turn of the caller, in the order of the calls.</summary>
    /// <param name="ct">Cancels the wait; a cancelled wait passes its turn on.</param>
    /// <returns>The turn; passing it lets the next caller through.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled before the turn came.</exception>
    internal async Task<Turn> Enter(CancellationToken ct)
    {
        var turn = new Turn();
        var previous = Interlocked.Exchange(ref _turn, turn.Passed);
        try
        {
            await previous.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // WHY: The next caller waits for this turn; pass it on once the previous one passes.
            _ = previous.ContinueWith(_ => turn.Pass(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            throw;
        }

        return turn;
    }

    /// <summary>One caller's turn at the gate.</summary>
    internal sealed class Turn
    {
        private readonly TaskCompletionSource _passed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Gets a task that completes when the turn is passed on.</summary>
        public Task Passed => _passed.Task;

        /// <summary>Passes the gate on to the next caller; passing it again does nothing.</summary>
        public void Pass() => _passed.TrySetResult();
    }
}
