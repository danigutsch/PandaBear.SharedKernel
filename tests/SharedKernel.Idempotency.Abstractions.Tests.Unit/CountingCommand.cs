namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>Command double that returns a fixed created identifier and counts how often it runs.</summary>
internal sealed class CountingCommand
{
    /// <summary>Gets the identifier every run returns.</summary>
    public static Guid CreatedId { get; } = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

    /// <summary>Gets how many times the command ran.</summary>
    public int Runs { get; private set; }

    /// <summary>Runs the command.</summary>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A successful result carrying <see cref="CreatedId" />.</returns>
    public ValueTask<Result<Guid>> Run(CancellationToken ct)
    {
        Runs++;
        return ValueTask.FromResult(Result.Ok(CreatedId));
    }
}
