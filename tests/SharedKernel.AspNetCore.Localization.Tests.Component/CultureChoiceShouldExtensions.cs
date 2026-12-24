using System.Net;

namespace SharedKernel.AspNetCore.Localization.Tests.Component;

/// <summary>Checks what the endpoint of the language switch answers.</summary>
internal static class CultureChoiceShouldExtensions
{
    /// <summary>Checks that the answer redirects to a local address and remembers the choice.</summary>
    /// <param name="answer">The answer.</param>
    /// <param name="address">The expected address, exactly as sent.</param>
    public static void ShouldLeadTo(this HttpResponseMessage answer, string address)
    {
        answer.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        answer.Headers.GetValues("Location").ShouldHaveSingleItem().ShouldBe(address);
        answer.Headers.Contains("Set-Cookie").ShouldBeTrue("an explicit choice is remembered");
    }

    /// <summary>Checks that the answer sets no cookie.</summary>
    /// <param name="answer">The answer.</param>
    public static void ShouldRememberNothing(this HttpResponseMessage answer) =>
        answer.Headers.Contains("Set-Cookie").ShouldBeFalse("only a choice of the visitor is remembered");
}
