namespace SharedKernel.CI.Forgejo.Tests.Unit;

/// <summary>Assertions on the requests that a test handler received.</summary>
internal static class RequestShouldExtensions
{
    /// <summary>Verifies that <paramref name="handler"/> received requests for exactly <paramref name="urls"/>, in order.</summary>
    public static void ShouldHaveRequested(this TestHttpMessageHandler handler, params string[] urls) =>
        handler.Requests.Select(static request => request.Message.RequestUri!.ToString()).ShouldBe(urls);
}
