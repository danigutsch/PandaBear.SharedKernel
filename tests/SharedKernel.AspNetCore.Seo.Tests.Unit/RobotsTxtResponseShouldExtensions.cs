namespace SharedKernel.AspNetCore.Seo.Tests.Unit;

/// <summary>Assertions on the response of the robots.txt endpoint.</summary>
internal static class RobotsTxtResponseShouldExtensions
{
    /// <summary>Asserts that the response declares plain UTF-8 text.</summary>
    /// <param name="response">The response to check.</param>
    public static void ShouldBePlainText(this HttpResponseMessage response) =>
        response.Content.Headers.ContentType.ShouldNotBeNull().ToString().ShouldBe("text/plain; charset=utf-8");
}
