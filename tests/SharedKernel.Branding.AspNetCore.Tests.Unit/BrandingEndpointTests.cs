using System.Net;
using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>Tests the public and management Branding endpoints.</summary>
public sealed class BrandingEndpointTests
{
    private const string Management = "/api/v1/branding/settings";

    [Fact]
    public async Task Public_read_returns_the_default_settings_before_the_first_revision()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start(withRevision: false);

        // Act
        using var response = await host.Client.GetAsync(new Uri("/api/v1/public/branding", UriKind.Relative), TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<BrandingSettingsDto>(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldNotBeNull().BrandName.ShouldBe("Default");
        response.Headers.CacheControl.ShouldNotBeNull().Public.ShouldBeTrue();
    }

    [Fact]
    public async Task Management_read_returns_the_settings_with_a_strong_entity_tag()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();

        // Act
        using var response = await host.Client.GetAsync(new Uri(Management, UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.ETag.ShouldNotBeNull().Tag.ShouldBe(host.CurrentTag());
    }

    [Fact]
    public async Task Management_read_is_unavailable_before_revisions_start()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start(withRevision: false);

        // Act
        using var response = await host.Client.GetAsync(new Uri(Management, UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Save_requires_a_precondition()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(BrandingTestHost.Defaults()), ifMatch: null);

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
    }

    [Fact]
    public async Task Save_with_the_current_tag_writes_the_next_revision()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        var settings = BrandingTestHost.Defaults();
        settings.BrandName = "Renamed";
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(settings), host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadFromJsonAsync<BrandingManagementSettingsDto>(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        body.ShouldNotBeNull().SourceRevision.ShouldBe(2);
        host.Store.Current!.Settings.BrandName.ShouldBe("Renamed");
    }

    [Fact]
    public async Task Save_with_a_stale_tag_fails_the_precondition_and_writes_nothing()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(BrandingTestHost.Defaults()), BrandingEntityTags.Format(InMemoryBrandingStore.Epoch, 99));

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        host.Store.Current!.SourceRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Save_that_lost_the_race_fails_the_precondition()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        host.Store.ThrowConflictOnSave = true;
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(BrandingTestHost.Defaults()), host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task Save_rejects_invalid_settings_with_validation_errors()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        var settings = BrandingTestHost.Defaults();
        settings.PrimaryColor = "red";
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(settings), host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        body.ShouldContain("PrimaryColor", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_applies_the_additional_validation_of_the_application()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start(
            static settings => Result.Invalid("Branding settings are invalid.", nameof(BrandingSettingsDto.TextColor), "Too little contrast."));
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(BrandingTestHost.Defaults()), host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        body.ShouldContain("Too little contrast.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_refuses_a_logo_URI_the_store_does_not_hold()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        var settings = BrandingTestHost.Defaults();
        settings.LogoUri = "https://elsewhere.example.test/logo.png";
        using var request = BrandingTestHost.Put(Management, JsonContent.Create(settings), host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        host.Store.Current!.SourceRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Logo_upload_stores_the_normalized_logo_and_the_public_route_serves_it_immutably()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var content = new ByteArrayContent([9, 9, 9]);
        content.Headers.ContentType = new("image/png");
        using var request = BrandingTestHost.Put($"{Management}/logo", content, host.CurrentTag());

        // Act
        using var uploaded = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);
        var logoUri = host.Store.Current!.Settings.LogoUri!;
        using var served = await host.Client.GetAsync(new Uri(logoUri, UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        uploaded.StatusCode.ShouldBe(HttpStatusCode.OK);
        served.StatusCode.ShouldBe(HttpStatusCode.OK);
        served.Content.Headers.ContentType!.MediaType.ShouldBe("image/webp");
        served.Headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
        var servedBytes = await served.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        servedBytes.ShouldBe(host.Intake.Outcome.Value.Content.ToArray());
    }

    [Fact]
    public async Task Logo_upload_with_a_stale_tag_skips_the_intake()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var content = new ByteArrayContent([9]);
        content.Headers.ContentType = new("image/png");
        using var request = BrandingTestHost.Put($"{Management}/logo", content, BrandingEntityTags.Format(InMemoryBrandingStore.Epoch, 50));

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        host.Intake.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Logo_upload_reports_a_bad_image_as_invalid()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        host.Intake.Outcome = Result.Invalid<BrandingLogo>("Logo upload is invalid.", "Content", "Not an image.");
        using var content = new ByteArrayContent([9]);
        using var request = BrandingTestHost.Put($"{Management}/logo", content, host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        host.Store.Current!.SourceRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Logo_upload_reports_a_scanner_outage_as_unavailable()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        host.Intake.Outcome = Result.Unavailable<BrandingLogo>("Logo upload scanner is unavailable.");
        using var content = new ByteArrayContent([9]);
        using var request = BrandingTestHost.Put($"{Management}/logo", content, host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Logo_removal_clears_the_logo_with_a_new_revision()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var delete = new HttpRequestMessage(HttpMethod.Delete, new Uri($"{Management}/logo", UriKind.Relative));
        delete.Headers.TryAddWithoutValidation("If-Match", host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(delete, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        host.Store.Current!.SourceRevision.ShouldBe(2);
    }

    [Fact]
    public async Task Logo_upload_requires_a_precondition()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var content = new ByteArrayContent([9]);
        using var request = BrandingTestHost.Put($"{Management}/logo", content, ifMatch: null);

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        host.Intake.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Logo_upload_that_lost_the_race_fails_the_precondition()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        host.Store.ThrowConflictOnSave = true;
        using var content = new ByteArrayContent([9]);
        using var request = BrandingTestHost.Put($"{Management}/logo", content, host.CurrentTag());

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
    }

    [Fact]
    public async Task Logo_upload_is_unavailable_before_revisions_start()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start(withRevision: false);
        using var content = new ByteArrayContent([9]);
        using var request = BrandingTestHost.Put($"{Management}/logo", content, BrandingEntityTags.Format(InMemoryBrandingStore.Epoch, 1));

        // Act
        using var response = await host.Client.SendAsync(request, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        host.Store.Current.ShouldBeNull();
    }

    [Fact]
    public async Task Logo_removal_requires_a_precondition()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var delete = new HttpRequestMessage(HttpMethod.Delete, new Uri($"{Management}/logo", UriKind.Relative));

        // Act
        using var response = await host.Client.SendAsync(delete, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionRequired);
        host.Store.Current!.SourceRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Logo_removal_with_a_stale_tag_fails_the_precondition_and_writes_nothing()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();
        using var delete = new HttpRequestMessage(HttpMethod.Delete, new Uri($"{Management}/logo", UriKind.Relative));
        delete.Headers.TryAddWithoutValidation("If-Match", BrandingEntityTags.Format(InMemoryBrandingStore.Epoch, 50));

        // Act
        using var response = await host.Client.SendAsync(delete, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        host.Store.Current!.SourceRevision.ShouldBe(1);
    }

    [Fact]
    public async Task Logo_removal_is_unavailable_before_revisions_start()
    {
        // Arrange
        await using var host = await BrandingTestHost.Start(withRevision: false);
        using var delete = new HttpRequestMessage(HttpMethod.Delete, new Uri($"{Management}/logo", UriKind.Relative));
        delete.Headers.TryAddWithoutValidation("If-Match", BrandingEntityTags.Format(InMemoryBrandingStore.Epoch, 1));

        // Act
        using var response = await host.Client.SendAsync(delete, TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Theory]
    [InlineData("not-a-hash")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public async Task Public_logo_route_answers_not_found_for_a_malformed_or_unknown_address(string address)
    {
        // Arrange
        await using var host = await BrandingTestHost.Start();

        // Act
        using var response = await host.Client.GetAsync(new Uri($"/api/v1/public/branding/logo/{address}", UriKind.Relative), TestContext.Current.CancellationToken);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
