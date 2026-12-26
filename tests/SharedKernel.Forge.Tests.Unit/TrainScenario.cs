using Microsoft.Extensions.Time.Testing;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>A merge train and the stack commands over a forge in memory, with a clock that only the pauses of the train move.</summary>
internal sealed class TrainScenario
{
    private readonly FakeTimeProvider _time = new();

    /// <summary>Gets the forge.</summary>
    public FakeForge Forge { get; } = new();

    /// <summary>Gets the Git work.</summary>
    public FakeTrainGit Git { get; } = new();

    /// <summary>Gets or sets the rules of the repository.</summary>
    public TrainPolicy Policy { get; set; } = Rows.Policy;

    /// <summary>Gets every line that was reported.</summary>
    public List<string> Lines { get; } = [];

    /// <summary>Gets the options of a run that gives up after ten rounds without work.</summary>
    public static TrainOptions TenRounds { get; } = new(TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(1), Watch: false);

    /// <summary>A stack of three onto the trunk: the lowest green, the middle pending, the highest without a check.</summary>
    public static TrainScenario StackOfThree()
    {
        var scenario = new TrainScenario();
        scenario.Forge.Add(1);
        scenario.Forge.Add(2, state: "pending", @base: "feat/1");
        scenario.Forge.Add(3, @base: "feat/2");
        scenario.Forge.States.Remove("sha3");
        return scenario;
    }

    /// <summary>Gets or sets the journal of the clone; without one the train has no lock and publishes nothing.</summary>
    public TrainJournal? Journal { get; set; }

    /// <summary>Gets the clock of the train, which only a pause of the train moves.</summary>
    public TimeProvider Time => _time;

    /// <summary>Returns the train over the fakes.</summary>
    public MergeTrain Train() => new(Forge, Git, Policy, _time, Pause, Journal);

    /// <summary>Runs the train until the queue is clear or the time is up.</summary>
    public async Task<TrainResult> RunTrain(CancellationToken cancellationToken) =>
        await Train().Run(TenRounds, Lines.Add, cancellationToken);

    /// <summary>Runs the train until the queue is clear or ten minutes of its clock have passed, and keeps watching an empty queue.</summary>
    public async Task<TrainResult> WatchTrain(CancellationToken cancellationToken) =>
        await Train().Run(TenRounds with { Watch = true }, Lines.Add, cancellationToken);

    /// <summary>Creates the stack commands.</summary>
    public StackedPullRequests Stack(StackGit? stackGit = null) => new(Forge, Git, stackGit, Policy, _time, Pause, Journal);

    private Task Pause(TimeSpan time, CancellationToken cancellationToken)
    {
        _time.Advance(time);
        return Task.CompletedTask;
    }
}
