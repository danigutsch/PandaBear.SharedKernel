using Microsoft.JSInterop;

namespace SharedKernel.Blazor.Tests;

/// <summary>
/// The browser as the live refresh island sees it. It gives the island its script on import, unless the script is
/// <see cref="Missing"/>, and can make the import wait. Asked for a refresh, the script refreshes the page and answers that it started,
/// or, while a navigation of the page is <see cref="InFlight"/>, keeps the refresh for later and answers that it did not.
/// </summary>
internal sealed class RefreshBrowser
{
    private readonly List<bool> _requests = [];
    private readonly RecordingNavigation _navigation;
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource? _importGate;

    /// <summary>Creates the browser of a page.</summary>
    /// <param name="navigation">The page, which the script refreshes.</param>
    public RefreshBrowser(RecordingNavigation navigation)
    {
        _navigation = navigation;
        Runtime = new RefreshScript(this);
    }

    /// <summary>Gets the JavaScript runtime to register for the island.</summary>
    public IJSRuntime Runtime { get; }

    /// <summary>Gets or sets a value indicating whether the host does not serve the script, so that the import fails.</summary>
    public bool Missing { get; set; }

    /// <summary>Gets or sets a value indicating whether a navigation of the page is in flight, so that a refresh waits.</summary>
    public bool InFlight { get; set; }

    /// <summary>Gets or sets a value indicating whether the circuit is gone when the island releases the script, so that the release fails.</summary>
    public bool Disconnected { get; set; }

    /// <summary>Gets the number of imports asked for so far.</summary>
    public int Imports { get; private set; }

    /// <summary>Gets, for every refresh asked for so far, whether the island said that the fallback interval asked for it.</summary>
    public IReadOnlyList<bool> Requests => _requests;

    /// <summary>Gets the number of times the island released the script.</summary>
    public int Released { get; private set; }

    /// <summary>Gets a task that completes when the island released the script, which it does without waiting for the release.</summary>
    public Task WhenReleased => _released.Task;

    /// <summary>Makes the next imports wait until <see cref="ReleaseImport"/>.</summary>
    public void HoldImport() => _importGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Lets the held imports go on.</summary>
    public void ReleaseImport() => _importGate?.SetResult();

    /// <summary>Answers an import of the island.</summary>
    /// <param name="identifier">The function the island called.</param>
    /// <param name="args">Its arguments.</param>
    /// <returns>The script.</returns>
    public async ValueTask<IJSObjectReference> Import(string identifier, object?[]? args)
    {
        identifier.ShouldBe("import");
        args.ShouldNotBeNull().ShouldBe(["./_content/PandaBear.SharedKernel.Blazor/PandaBear.SharedKernel.Blazor.lib.module.js"]);
        Imports++;
        if (_importGate is not null)
        {
            await _importGate.Task;
        }

        return Missing ? throw new JSException("Failed to fetch dynamically imported module.") : new RefreshModule(this);
    }

    /// <summary>Answers a call of the script.</summary>
    /// <param name="identifier">The function the island called.</param>
    /// <param name="args">Its arguments.</param>
    /// <returns>Whether the refresh started.</returns>
    public bool Refresh(string identifier, object?[]? args)
    {
        identifier.ShouldBe("refresh");
        _requests.Add(args.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBeOfType<bool>());
        if (InFlight)
        {
            return false;
        }

        _navigation.Refresh();
        return true;
    }

    /// <summary>Counts a release of the script.</summary>
    public void Release()
    {
        Released++;
        _released.TrySetResult();
        if (Disconnected)
        {
            throw new JSDisconnectedException("The circuit is gone.");
        }
    }
}
