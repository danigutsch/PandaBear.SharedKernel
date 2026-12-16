using System.Net;
using SharedKernel.HttpClients;
using SharedKernel.Testing;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Tests that the management client sends and requires strong entity tags.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.ManagementClientCapability)]
public sealed class BrandingManagementClientTests
{
    private const string Path = "/api/v1/branding/settings";
    [Fact]
    public async Task GetSettings_returns_the_document_with_its_strong_entity_tag()
    {
        // Arrange
        var (sut, handler) = BrandingManagementClientFixtures.Create(BrandingManagementClientFixtures.Ok("\"abc:3\""));

        // Act
        var outcome = await sut.GetSettings(TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        outcome.Value!.EntityTag.ShouldBe("\"abc:3\"");
        outcome.Value.Settings.SourceRevision.ShouldBe(3);
        handler.LastRequest!.PathAndQuery.ShouldBe(Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("W/\"abc:3\"")]
    public async Task GetSettings_treats_a_missing_or_weak_tag_as_a_malformed_body(string? entityTag)
    {
        // Arrange
        var (sut, _) = BrandingManagementClientFixtures.Create(BrandingManagementClientFixtures.Ok(entityTag));

        // Act
        var outcome = await sut.GetSettings(TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.MalformedBody);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, HttpOutcomeKind.NotFound)]
    [InlineData(HttpStatusCode.Unauthorized, HttpOutcomeKind.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, HttpOutcomeKind.Forbidden)]
    public async Task GetSettings_carries_a_failed_status_without_a_document(HttpStatusCode status, HttpOutcomeKind kind)
    {
        // Arrange
        var (sut, _) = BrandingManagementClientFixtures.Create(new HttpResponseMessage(status));

        // Act
        var outcome = await sut.GetSettings(TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(kind);
        outcome.StatusCode.ShouldBe(status);
        outcome.Value.ShouldBeNull();
    }

    [Fact]
    public async Task SaveSettings_sends_the_full_state_with_if_match()
    {
        // Arrange
        var (sut, handler) = BrandingManagementClientFixtures.Create(BrandingManagementClientFixtures.Ok(null));
        var request = BrandingSettingsTestData.ValidRequest();

        // Act
        var outcome = await sut.SaveSettings(request, "\"abc:3\"", TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.Succeeded);
        var message = handler.LastRequest!.Message;
        message.Method.ShouldBe(HttpMethod.Put);
        message.Headers.IfMatch.ShouldHaveSingleItem().Tag.ShouldBe("\"abc:3\"");
        handler.LastRequest.PathAndQuery.ShouldBe(Path);
    }

    [Fact]
    public async Task UploadLogo_puts_the_bytes_to_the_logo_route_with_if_match()
    {
        // Arrange
        var (sut, handler) = BrandingManagementClientFixtures.Create(BrandingManagementClientFixtures.Ok(null));
        using var content = new MemoryStream([1, 2, 3]);

        // Act
        await sut.UploadLogo(content, "image/png", "\"abc:3\"", TestContext.Current.CancellationToken);

        // Assert
        var message = handler.LastRequest!.Message;
        message.Method.ShouldBe(HttpMethod.Put);
        handler.LastRequest.PathAndQuery.ShouldBe($"{Path}/logo");
        message.Content!.Headers.ContentType!.MediaType.ShouldBe("image/png");
        message.Headers.IfMatch.ShouldHaveSingleItem().Tag.ShouldBe("\"abc:3\"");
    }

    [Fact]
    public async Task RemoveLogo_deletes_the_logo_with_if_match()
    {
        // Arrange
        var (sut, handler) = BrandingManagementClientFixtures.Create(BrandingManagementClientFixtures.Ok(null));

        // Act
        await sut.RemoveLogo("\"abc:3\"", TestContext.Current.CancellationToken);

        // Assert
        handler.LastRequest!.Message.Method.ShouldBe(HttpMethod.Delete);
        handler.LastRequest.PathAndQuery.ShouldBe($"{Path}/logo");
    }

    [Fact]
    public async Task SaveSettings_maps_a_failed_precondition()
    {
        // Arrange
        var (sut, _) = BrandingManagementClientFixtures.Create(new HttpResponseMessage(HttpStatusCode.PreconditionFailed));

        // Act
        var outcome = await sut.SaveSettings(BrandingSettingsTestData.ValidRequest(), "\"old\"", TestContext.Current.CancellationToken);

        // Assert
        outcome.Kind.ShouldBe(HttpOutcomeKind.PreconditionFailed);
    }
}
