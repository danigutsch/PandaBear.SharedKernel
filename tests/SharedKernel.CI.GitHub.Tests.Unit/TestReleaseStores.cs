namespace SharedKernel.CI.GitHub.Tests.Unit;

/// <summary>Creates release stores for <c>owner/name</c> that send through a test handler.</summary>
internal static class TestReleaseStores
{
    private static readonly System.Net.Http.Headers.ProductInfoHeaderValue UserAgent = new("sharedkernel-test", "1.0");

    /// <summary>Returns a store that sends no token.</summary>
    public static GitHubReleaseStore Anonymous(TestHttpMessageHandler handler) => new(handler, "owner/name", UserAgent, null);

    /// <summary>Returns a store that sends the token <c>secret</c>.</summary>
    public static GitHubReleaseStore Authenticated(TestHttpMessageHandler handler) => new(handler, "owner/name", UserAgent, "secret");
}
