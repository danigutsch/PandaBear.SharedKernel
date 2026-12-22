namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on refused Forgejo smoke declarations.</summary>
internal static class ForgejoSmokeDeclarationShouldExtensions
{
    /// <summary>Verifies exit code 2 for an invalid declaration, with no secret read and no transport opened.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldRefuseForgejoSmokeDeclarationUnused(this (int ExitCode, string Output) result, ForgejoSmokeFixture fixture)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Forgejo smoke declaration", StringComparison.Ordinal);
        fixture.SecretReads.ShouldBe(0);
        fixture.Transports.ShouldBe(0);
    }
}
