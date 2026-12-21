namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the exit code and transcript of an Immich command.</summary>
internal static class ImmichShouldExtensions
{
    /// <summary>Verifies that the command exited with code 2 and reported that Immich did not confirm the declared state.</summary>
    /// <param name="result">The exit code and complete transcript.</param>
    public static void ShouldBeUnconfirmedByImmich(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
    }

    /// <summary>Verifies that the declaration was refused as invalid before any credential was read or any request was sent.</summary>
    /// <param name="result">The exit code and complete transcript.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldRefuseTheImmichDeclarationUnused(this (int ExitCode, string Output) result, ImmichFixture fixture)
    {
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("Invalid Immich site declaration", StringComparison.Ordinal);
        fixture.SecretReads.ShouldBe(0);
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
