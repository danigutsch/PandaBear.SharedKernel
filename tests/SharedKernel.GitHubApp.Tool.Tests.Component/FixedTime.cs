namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>A clock that always tells the same time.</summary>
/// <param name="Now">The time.</param>
internal sealed class FixedTime(DateTimeOffset Now) : TimeProvider
{
    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;
}
