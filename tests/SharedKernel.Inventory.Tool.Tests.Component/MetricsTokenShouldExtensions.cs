namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions about what a <c>metrics token</c> command left on the server.</summary>
internal static class MetricsTokenShouldExtensions
{
    /// <summary>Verifies that the command exited with code 2 before it sent any request.</summary>
    /// <param name="run">The recorded command outcome.</param>
    /// <param name="server">The server that must not have been contacted.</param>
    public static void ShouldBeRefusedBeforeAnyRequest(this ScreenedRun run, FakeTechnitiumTokens server)
    {
        run.ExitCode.ShouldBe(2);
        server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that the server holds no token and no user other than the administrator.</summary>
    /// <param name="server">The server to inspect.</param>
    public static void ShouldHaveNoMintedAccount(this FakeTechnitiumTokens server)
    {
        server.Tokens.ShouldBeEmpty();
        server.Users.ShouldBe(["admin"]);
    }
}
