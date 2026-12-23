namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>A clock that always reads the same instant; its timers run in real time.</summary>
internal sealed class FixedClock : TimeProvider
{
    /// <summary>The instant the clock reads.</summary>
    public static readonly DateTimeOffset Now = new(2030, 5, 6, 7, 8, 9, TimeSpan.Zero);

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;
}
