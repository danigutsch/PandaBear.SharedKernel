namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Helpers of the withdrawal tests.</summary>
internal static class WithdrawalCookies
{
    /// <summary>Starts a visitor who holds Google, session and uncovered cookies.</summary>
    /// <param name="app">The site.</param>
    /// <returns>The visitor.</returns>
    public static Visitor HoldingEverything(ConsentTestApp app)
    {
        var visitor = app.Visit();
        foreach (var name in new[] { "_ga", "_ga_ABC123", "_gcl_au", "session", "other" })
        {
            visitor.Hold(name, "x");
        }

        return visitor;
    }

    /// <summary>Lists the names of the cookies a response expires.</summary>
    /// <param name="response">The response.</param>
    /// <returns>The names.</returns>
    public static string[] Expired(HttpResponseMessage response) =>
        [.. response.Headers.GetValues("Set-Cookie")
            .Where(static value => value.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase))
            .Select(static value => value.Split('=')[0])];
}
