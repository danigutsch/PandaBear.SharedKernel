namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on what the ntfy commands started.</summary>
internal static class NtfyShouldExtensions
{
    /// <summary>Verifies that no credential was read and no transport was opened.</summary>
    /// <param name="fixture">The fixture that ran the commands.</param>
    public static void ShouldHaveStartedNothing(this NtfyFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        fixture.SecretReads.ShouldBe(0);
        fixture.Transports.ShouldBe(0);
    }

    /// <summary>Verifies that no credential was read, no transport was opened and neither server received a request.</summary>
    /// <param name="fixture">The fixture that ran the commands.</param>
    public static void ShouldHaveTouchedNothing(this NtfyFixture fixture)
    {
        fixture.ShouldHaveStartedNothing();
        fixture.Primary.Requests.ShouldBeEmpty();
        fixture.Standby.Requests.ShouldBeEmpty();
    }
}
