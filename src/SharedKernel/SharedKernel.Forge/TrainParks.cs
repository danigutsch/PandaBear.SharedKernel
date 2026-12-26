using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>The pull requests that a train has a verdict about, each with the head that the verdict is about.</summary>
/// <param name="say">Reports what happens.</param>
internal sealed class TrainParks(Action<string> say)
{
    private readonly Dictionary<long, string> _reasons = [];
    private readonly Dictionary<long, QueuedPullRequest> _rows = [];

    /// <summary>Gets why each parked pull request is parked, by number.</summary>
    public IReadOnlyDictionary<long, string> Reasons => _reasons;

    /// <summary>Gets the row that each park is about, by number.</summary>
    public IReadOnlyDictionary<long, QueuedPullRequest> Rows => _rows;

    /// <summary>Returns the head that each park is about, by number, which is what the next reading of the queue skips.</summary>
    public Dictionary<long, string> Heads() => _rows.ToDictionary(static entry => entry.Key, static entry => entry.Value.Sha);

    /// <summary>Parks a pull request at its head and says why.</summary>
    public void Park(QueuedPullRequest row, string why)
    {
        _reasons[row.Number] = why;
        _rows[row.Number] = row;
        say(string.Create(CultureInfo.InvariantCulture, $"#{row.Number} {row.Head} PARKED: {why}"));
    }

    /// <summary>Forgets the park of a pull request and returns whether there was one.</summary>
    public bool Forget(long number)
    {
        _reasons.Remove(number);
        return _rows.Remove(number);
    }
}
