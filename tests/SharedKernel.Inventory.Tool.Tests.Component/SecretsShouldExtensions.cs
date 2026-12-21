namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on refused <c>secrets</c> commands.</summary>
internal static class SecretsShouldExtensions
{
    /// <summary>Verifies that the command refused the declaration with exit code 2.</summary>
    /// <param name="result">The recorded outcome.</param>
    public static void ShouldRefuseSecretsDeclaration(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
    }

    /// <summary>Verifies that the command refused the declaration and never started <c>sops</c>.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldRefuseSecretsDeclarationWithoutStartingSops(this (int ExitCode, string Output) result, SecretsFixture fixture)
    {
        result.ShouldRefuseSecretsDeclaration();
        fixture.Sops.Starts.ShouldBeEmpty();
    }
}
