using SharedKernel.Aspire.Hosting.Umami.Testing;

namespace SharedKernel.TestServices.Host;

/// <summary>The shared test services that the host started, the values it hands over for them, and the way to stop them.</summary>
/// <param name="values">Each environment variable that the tests read, with its value, in the order of <see cref="SharedTestServices.Variables"/>.</param>
/// <param name="stop">Stops the services by disposing the application that owns their containers.</param>
internal sealed class StartedTestServices(IReadOnlyList<(string Variable, string Value)> values, Func<ValueTask> stop) : IAsyncDisposable
{
    /// <summary>Gets each environment variable that the tests read, with its value; the values can carry passwords.</summary>
    public IReadOnlyList<(string Variable, string Value)> Values { get; } = values;

    /// <summary>Gets the names of the containers that the application started for the selection, dependencies included, in name order.</summary>
    public IReadOnlyList<string> Containers { get; init; } = [];

    /// <summary>
    /// Gets the line that the host writes to its output once the services run: the containers it started and the variables it hands
    /// over, never a value. A run's evidence shows from it what a selection really provisioned.
    /// </summary>
    public string StartRecord
    {
        get
        {
            var handedOver = string.Join(", ", Values.Select(static value => value.Value == UmamiTestWebsite.Unavailable ? value.Variable + " (unavailable)" : value.Variable));
            return $"The test services started the containers {string.Join(", ", Containers)} and hand over {handedOver}.";
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await stop();
}
