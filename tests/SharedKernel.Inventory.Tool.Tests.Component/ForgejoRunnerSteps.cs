namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the <c>forgejo runners</c> commands against a fixture.</summary>
internal static class ForgejoRunnerSteps
{
    /// <summary>Mints the registration of <paramref name="owner"/> and <paramref name="name"/> into <paramref name="output"/>.</summary>
    internal static async Task<(int ExitCode, string Output)> Mint(ForgejoFixture fixture, string owner, string name, string output, string? declaration = null, string? token = FakeForgejo.Token, string? delegateToken = FakeForgejo.DelegateToken)
        => await fixture.Run("runners", "mint", declaration ?? ForgejoDeclarations.WithRunners(), token, arguments: ["--owner", owner, "--name", name, "--output", output], delegateToken: delegateToken).ConfigureAwait(false);

    /// <summary>Asks for the queue, optionally refusing while it is not empty.</summary>
    internal static async Task<(int ExitCode, string Output)> Queue(ForgejoFixture fixture, bool refuse, string? declaration = null, string? token = FakeForgejo.Token)
        => await fixture.Run("runners", "queue", declaration ?? ForgejoFixture.Declaration, token, arguments: refuse ? ["--refuse-if-busy"] : null).ConfigureAwait(false);

    /// <summary>Verifies the declared runners.</summary>
    internal static async Task<(int ExitCode, string Output)> Verify(ForgejoFixture fixture, string? declaration = null, string? token = FakeForgejo.Token)
        => await fixture.Run("runners", "verify", declaration ?? ForgejoDeclarations.WithRunners(), token).ConfigureAwait(false);

    /// <summary>Makes the fixture instance serve the declared organization runner correctly: online, with the declared label, once.</summary>
    internal static void ServeDeclared(ForgejoFixture fixture)
        => fixture.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
}
