namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the exit code and transcript of a <c>jellyfin</c> command.</summary>
internal static class JellyfinShouldExtensions
{
    /// <summary>Verifies that the command exited with code 2 because the server refused the declared administrator credential.</summary>
    /// <param name="result">The exit code and complete transcript.</param>
    public static void ShouldReportRefusedAdministrator(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("refused the declared administrator credential", StringComparison.Ordinal);
    }

    /// <summary>Verifies that no credential was read and no transport was opened.</summary>
    /// <param name="fixture">The fixture that ran the commands.</param>
    public static void ShouldHaveStartedNothing(this JellyfinFixture fixture)
    {
        fixture.SecretReads.ShouldBe(0);
        fixture.Transports.ShouldBe(0);
    }

    /// <summary>Verifies that no credential was read, no transport was opened and the server received no request.</summary>
    /// <param name="fixture">The fixture that ran the commands.</param>
    public static void ShouldHaveTouchedNothing(this JellyfinFixture fixture)
    {
        fixture.ShouldHaveStartedNothing();
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
