namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests which Set-Cookie headers the audit treats as an expiry of a cookie.</summary>
public sealed class ExpiryAuditTests
{
    [Fact]
    public async Task A_deletion_written_by_the_framework_is_allowed()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        visitor.Hold("stats", "x");

        // Act
        using var response = await visitor.Decide("reject");

        // Assert
        response.Headers.GetValues("Set-Cookie").ShouldContain(value => value.StartsWith("stats=;", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("stats=; Max-Age=0", true)]
    [InlineData("stats=; Expires=Thu, 01 Jan 1970 00:00:00 GMT", true)]
    [InlineData("stats=v; Path=/; Expires=Thu, 01 Jan 1970 00:00:00 GMT", false)]
    [InlineData("stats=expires=Thu, 01 Jan 1970; Path=/", false)]
    [InlineData("stats=v; Path=/expires=Thu, 01 Jan 1970", false)]
    [InlineData("stats=; Max-Age=3600; Expires=Thu, 01 Jan 1970 00:00:00 GMT", false)]
    [InlineData("stats=; Max-Age=3600", false)]
    [InlineData("stats", false)]
    public async Task Only_an_empty_value_that_is_already_expired_passes_for_a_category_that_is_not_granted(string header, bool allowed)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Get("/raw?header=" + Uri.EscapeDataString(header));

        // Assert
        response.Headers.TryGetValues("Set-Cookie", out var cookies).ShouldBe(allowed);
        if (allowed)
        {
            cookies!.ShouldHaveSingleItem().ShouldBe(header);
        }
    }
}
