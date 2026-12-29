using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// The data of <see cref="LivePage"/>: notes that its form adds and a revision that every change raises. Each change publishes the
/// change signal the page listens to. A test can hold the form's handler after it published, and change the data from elsewhere.
/// </summary>
/// <param name="hub">The hub the changes are published on.</param>
internal sealed class LiveNotes(ChangeSignalHub hub)
{
    /// <summary>The channel of the notes.</summary>
    public const string Channel = "notes";

    /// <summary>The topic the page listens to.</summary>
    public static readonly ChangeTopic Topic = new(Channel);

    private readonly Lock _gate = new();
    private readonly List<string> _notes = [];
    private TaskCompletionSource? _hold;
    private int _revision;

    /// <summary>Gets the notes added so far.</summary>
    public IReadOnlyList<string> All
    {
        get
        {
            lock (_gate)
            {
                return [.. _notes];
            }
        }
    }

    /// <summary>Gets the number of changes so far, by the form and from elsewhere.</summary>
    public int Revision => Volatile.Read(ref _revision);

    /// <summary>Gets a task that the form's handler awaits after it published its change; complete unless <see cref="Hold"/> was called.</summary>
    public Task Released
    {
        get
        {
            lock (_gate)
            {
                return _hold?.Task ?? Task.CompletedTask;
            }
        }
    }

    /// <summary>Makes the form's handler wait after it published its change, until <see cref="Release"/>.</summary>
    public void Hold()
    {
        lock (_gate)
        {
            _hold ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    /// <summary>Lets a held handler go on.</summary>
    public void Release()
    {
        lock (_gate)
        {
            _hold?.TrySetResult();
            _hold = null;
        }
    }

    /// <summary>Adds a note and publishes the change.</summary>
    /// <param name="text">The note.</param>
    public void Add(string text)
    {
        lock (_gate)
        {
            _notes.Add(text);
        }

        Touch();
    }

    /// <summary>Changes the data without the form, as another writer does, and publishes the change.</summary>
    public void Touch()
    {
        Interlocked.Increment(ref _revision);
        hub.Publish(Topic);
    }
}
