using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.IntegrationTesting;

/// <summary>
/// An xUnit assembly (or class) fixture for system tests: it starts an Aspire application per profile on the first demand, once per test
/// run, gives each profile its own folder of a private <see cref="TestWorkspace"/>, and on disposal stops every application and removes the
/// workspace. Nothing starts until a test asks, so tests that need no application pay nothing. <see cref="Stop"/> stops one profile early,
/// such as from the collection fixture of the tests that need an application of their own. Subclass it and implement <see cref="Start"/>;
/// for an AppHost project use <see cref="AspireAppHostFixture{TAppHost}"/>.
/// </summary>
public abstract class AspireSystemFixture : IAsyncDisposable
{
    /// <summary>The profile <see cref="Application(CancellationToken)"/> starts.</summary>
    public const string DefaultProfile = "default";

    private readonly OnDemandResources<AspireProfileRun> _applications;
    private readonly Lazy<TestWorkspace> _workspace;
    private volatile bool _disposing;

    /// <summary>Initializes the fixture; the workspace is created with the first application.</summary>
    protected AspireSystemFixture()
    {
        _workspace = new Lazy<TestWorkspace>(() => TestWorkspace.Create(WorkspaceName), LazyThreadSafetyMode.ExecutionAndPublication);
        _applications = new OnDemandResources<AspireProfileRun>(StartProfile);
    }

    /// <summary>Gets the workspace of this run; created on first use.</summary>
    public TestWorkspace Workspace => _workspace.Value;

    /// <summary>Gets the readable prefix of the workspace folder name.</summary>
    protected abstract string WorkspaceName { get; }

    /// <summary>Gets the application of the default profile, starting it on the first demand.</summary>
    /// <param name="ct">The caller's token; cancelling it abandons only this wait.</param>
    /// <returns>The started application.</returns>
    public async Task<AspireTestApplication> Application(CancellationToken ct) => await Application(DefaultProfile, ct).ConfigureAwait(false);

    /// <summary>Gets the application of a profile, starting it on the first demand; every later caller shares it until it is stopped.</summary>
    /// <param name="profile">The profile, which names its own application and folder.</param>
    /// <param name="ct">The caller's token; cancelling it abandons only this wait.</param>
    /// <returns>The started application.</returns>
    /// <exception cref="ArgumentException"><paramref name="profile"/> is blank.</exception>
    /// <exception cref="ObjectDisposedException">The fixture was disposed.</exception>
    public async Task<AspireTestApplication> Application(string profile, CancellationToken ct) => await ApplicationOf(_applications.Get(profile, ct)).ConfigureAwait(false);

    /// <summary>
    /// Stops the application of one profile and removes its folder; the other profiles keep running. The next demand of the profile starts
    /// it again, in an empty folder, once this stop has finished, even when it failed. A profile that never started is left alone.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>
    /// A task that completes when the application is stopped and its folder removed. It faults with the failure of stopping the application
    /// or of removing its folder, or with an <see cref="AggregateException"/> that holds both.
    /// </returns>
    /// <remarks>
    /// Call it after the tests that use the profile have finished, such as from the <c>DisposeAsync</c> of their collection fixture. A test
    /// that asks for the profile while it stops gets the stopping application or the next one. After the fixture is disposed it does nothing.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="profile"/> is blank.</exception>
    public async ValueTask Stop(string profile) => await _applications.Release(profile).ConfigureAwait(false);

    /// <summary>Stops every started application, then removes the workspace.</summary>
    /// <returns>A task that completes when everything is cleaned up.</returns>
    /// <exception cref="AggregateException">
    /// Stopping an application or removing the workspace failed; the workspace is removed even when stopping failed, and every failure is
    /// reported.
    /// </exception>
    [SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "The workspace is removed before stop failures are reported.")]
    public async ValueTask DisposeAsync()
    {
        // WHY: The workspace removal below takes every profile folder with it.
        _disposing = true;
        Exception? stopFailure = null;
        try
        {
            await _applications.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            stopFailure = failure;
        }

        Exception? workspaceFailure = null;
        if (_workspace.IsValueCreated)
        {
            try
            {
                await _workspace.Value.DisposeAsync().ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                workspaceFailure = failure;
            }
        }

        GC.SuppressFinalize(this);
        Exception[] failures = [.. new[] { stopFailure, workspaceFailure }.OfType<Exception>()];
        if (failures.Length > 0)
        {
            throw new AggregateException("Stopping the system test applications or removing their workspace failed.", failures);
        }
    }

    /// <summary>
    /// Starts the application of a profile. Called once per profile and start, synchronously on the first caller's thread (Aspire reads
    /// metadata from the synchronous call stack, so a resource-only builder must be created here, in the test assembly). A profile started
    /// again after <see cref="Stop"/> is started on the thread of the demand that follows the stop.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <param name="folder">The profile's own empty folder of the workspace.</param>
    /// <param name="ct">A token owned by the fixture, cancelled when it is disposed or the profile is stopped.</param>
    /// <returns>The started application.</returns>
    protected abstract Task<AspireTestApplication> Start(string profile, string folder, CancellationToken ct);

    private static async Task<AspireTestApplication> ApplicationOf(Task<AspireProfileRun> run)
    {
        var profileRun = await run.ConfigureAwait(false);
        return profileRun.Application;
    }

    private async Task<AspireProfileRun> StartProfile(string profile, CancellationToken ct)
    {
        var folder = Workspace.Folder(profile);
        if (Directory.EnumerateFileSystemEntries(folder).Any())
        {
            // WHY: A start that failed before its profile was stopped can leave files behind; only a restart ever finds them.
            await Workspace.RemoveFolder(profile).ConfigureAwait(false);
            folder = Workspace.Folder(profile);
        }

        var application = await Start(profile, folder, ct).ConfigureAwait(false);
        return new AspireProfileRun(application, async () =>
        {
            if (!_disposing)
            {
                await Workspace.RemoveFolder(profile).ConfigureAwait(false);
            }
        });
    }
}
