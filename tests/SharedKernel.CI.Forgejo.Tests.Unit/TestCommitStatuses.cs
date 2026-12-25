namespace SharedKernel.CI.Forgejo.Tests.Unit;

/// <summary>Creates commit status readers for <c>owner/name</c> that send through a test handler.</summary>
internal static class TestCommitStatuses
{
    private static readonly System.Net.Http.Headers.ProductInfoHeaderValue UserAgent = new("sharedkernel-test", "1.0");
    private static readonly Uri Server = new("https://forge.example");

    /// <summary>Returns a reader that sends no token.</summary>
    public static ForgejoCommitStatuses Anonymous(TestHttpMessageHandler handler) => new(handler, Server, "owner/name", UserAgent, null);

    /// <summary>Returns a reader that sends the token <c>secret</c>.</summary>
    public static ForgejoCommitStatuses Authenticated(TestHttpMessageHandler handler) => new(handler, Server, "owner/name", UserAgent, "secret");
}
