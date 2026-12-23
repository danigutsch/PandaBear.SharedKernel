using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests that the consent settings and the catalog are checked when the host starts, and that registration order errors name the missing call.</summary>
public sealed class ConsentRegistrationTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("a=b")]
    [InlineData("a\\b")]
    public async Task A_cookie_name_that_is_not_a_cookie_name_stops_the_host(string name)
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.CookieName = name);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(ConsentOptions.CookieName), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(401)]
    public async Task A_lifetime_outside_zero_to_four_hundred_days_stops_the_host(int days)
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.Lifetime = TimeSpan.FromDays(days));

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(ConsentOptions.Lifetime), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("consent")]
    [InlineData("/")]
    [InlineData("/consent/")]
    [InlineData("//evil.example")]
    [InlineData("")]
    public async Task An_endpoint_prefix_that_is_not_a_plain_local_path_stops_the_host(string prefix)
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.EndpointPrefix = prefix);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(ConsentOptions.EndpointPrefix), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example")]
    [InlineData("home")]
    public async Task A_default_return_path_that_is_not_a_local_path_stops_the_host(string path)
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.DefaultReturnPath = path);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(ConsentOptions.DefaultReturnPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_setting_never_repeats_its_value_in_the_failure()
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.CookieName = "bad;secret-name");

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldNotContain("secret-name", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Another_feature_that_claims_the_consent_cookie_stops_the_host_with_both_features_named()
    {
        // Arrange
        var thief = new ProcessingDeclaration(
            "Thief",
            "Takes the name.",
            ConsentCategory.Functional,
            [new CookieDeclaration("consent", "Takes the name.", ConsentCategory.Functional)]);

        // Act
        var start = async () => await ConsentTestApp.StartFailing([thief], null);

        // Assert
        var exception = await start.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("'Thief'", StringComparison.Ordinal);
        exception.Message.ShouldContain($"'{ConsentHostApplicationBuilderExtensions.FeatureName}'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_defaults_are_six_months_signals_honoured_and_a_consent_prefix()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start();

        // Act
        var options = app.Services.GetRequiredService<IOptions<ConsentOptions>>().Value;

        // Assert
        options.CookieName.ShouldBe("consent");
        options.Lifetime.ShouldBe(TimeSpan.FromDays(182));
        options.HonorPrivacySignals.ShouldBeTrue();
        options.EndpointPrefix.ShouldBe("/consent");
        options.DefaultReturnPath.ShouldBe("/");
        options.NoticeVersion.ShouldBeNull();
        options.RecordTimeout.ShouldBe(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Use_and_map_without_add_name_the_missing_registration()
    {
        // Arrange
        var builder = WebApplication.CreateBuilder(["--hostBuilder:reloadConfigOnChange=false"]);
        using var app = builder.Build();

        // Act
        var use = () => app.UseConsent();
        var map = () => ((IEndpointRouteBuilder)app).MapConsent();

        // Assert
        use.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(ConsentHostApplicationBuilderExtensions.AddConsent), StringComparison.Ordinal);
        map.ShouldThrow<InvalidOperationException>().Message.ShouldContain(nameof(ConsentHostApplicationBuilderExtensions.AddConsent), StringComparison.Ordinal);
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        // Act
        var add = () => ConsentHostApplicationBuilderExtensions.AddConsent(null!);
        var use = () => ConsentApplicationBuilderExtensions.UseConsent(null!);
        var map = () => ConsentApplicationBuilderExtensions.MapConsent(null!);
        var accessor = () => new ConsentAccessor(new PrivacyCatalog([]), Options.Create(new ConsentOptions())).GetState(null!);

        // Assert
        add.ShouldThrow<ArgumentNullException>();
        use.ShouldThrow<ArgumentNullException>();
        map.ShouldThrow<ArgumentNullException>();
        accessor.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void The_telemetry_names_follow_the_standard()
    {
        // Act, Assert
        ConsentTelemetry.MeterName.ShouldBe("SharedKernel.AspNetCore.Consent");
        ConsentTelemetry.UndeclaredCookiesCounterName.ShouldBe("sharedkernel.consent.cookies.undeclared");
        ConsentTelemetry.BlockedCookiesCounterName.ShouldBe("sharedkernel.consent.cookies.blocked");
        ConsentTelemetry.DecisionsCounterName.ShouldBe("sharedkernel.consent.decisions");
        ConsentTelemetry.CategoryTag.ShouldBe("sharedkernel.consent.category");
        ConsentTelemetry.DecisionTag.ShouldBe("sharedkernel.consent.decision");
        ConsentTelemetry.UndeclaredCookieEventId.ShouldBe(4701);
        ConsentTelemetry.RecordFailuresCounterName.ShouldBe("sharedkernel.consent.records.failed");
        ConsentTelemetry.RecordNotStoredEventId.ShouldBe(4702);
    }

    [Fact]
    public async Task The_antiforgery_declaration_that_other_packages_register_is_the_one_consent_registers()
    {
        // Arrange
        await using var app = ConsentTestApp.Build("Production", [AntiforgeryCookieDeclaration.Create()], null, out var logs, out var meters);
        using var _ = logs;
        using var __ = meters;

        // Act
        var declarations = app.Services.GetServices<ProcessingDeclaration>();

        // Assert
        declarations.Count(declaration => declaration.Feature == "Antiforgery").ShouldBe(1);
    }
}
