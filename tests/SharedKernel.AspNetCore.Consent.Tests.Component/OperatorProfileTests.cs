using System.Globalization;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests that the operator profile is read from settings and that a wrong one stops the host with the setting's name and no value.</summary>
public sealed class OperatorProfileTests
{
    private static readonly ProcessingDeclaration Mail = new(
        "Mail",
        "Sends a newsletter.",
        ConsentCategory.Marketing,
        dataFlow: new DataFlowDeclaration(["e-mail address"], new ProcessorDeclaration("Example Mailer", "Southland", selfHosted: false)));

    [Fact]
    public async Task Every_setting_reaches_the_registered_profile()
    {
        // Act
        var profile = await OperatorProfileApp.Start(OperatorProfileApp.Complete());

        // Assert
        profile.LegalName.ShouldBe("Example Tours Ltd");
        profile.PostalAddress.ShouldBe("1 Example Street, Exampletown");
        profile.Email.ShouldBe("privacy@tours.example");
        profile.ServerLogRetention.ShouldBe(TimeSpan.FromDays(30));
        profile.Regions.ShouldBe(["Northland"]);
        profile.Regimes.ShouldBe([PrivacyRegime.Gdpr, PrivacyRegime.Lgpd]);
        profile.Identification.Select(line => (line.Label, line.Value)).ShouldBe([("Company number", "12345"), ("Share capital", "1000")]);
        var officer = profile.DataProtectionOfficer.ShouldNotBeNull();
        officer.Name.ShouldBe("Example Officer");
        officer.Email.ShouldBe("officer@tours.example");
        var representative = profile.Representative.ShouldNotBeNull();
        representative.Name.ShouldBe("Example Representative Ltd");
        representative.PostalAddress.ShouldBe("2 Example Street, Exampletown");
        representative.Email.ShouldBe("representative@tours.example");
        var authority = profile.SupervisoryAuthorities.ShouldHaveSingleItem();
        authority.Name.ShouldBe("Example Authority");
        authority.ComplaintAddress.ShouldBe(new Uri("https://authority.example/complaints"));
        authority.Region.ShouldBe("Northland");
        var statement = profile.Retention.ShouldHaveSingleItem();
        statement.Label.ShouldBe("Booking requests");
        statement.Period.ShouldBe(TimeSpan.FromDays(365));
        var transfer = profile.Transfers.ShouldHaveSingleItem();
        transfer.Processor.ShouldBe("Example Mailer");
        transfer.Safeguard.ShouldBe(TransferSafeguard.StandardContractualClauses);
        transfer.CopyAddress.ShouldBe(new Uri("https://tours.example/clauses"));
        profile.LegalBases.Select(basis => (basis.Feature, basis.Basis, basis.Interest)).ShouldBe(
            [("Counter", LegalBasis.LegitimateInterests, "Knowing which pages are read"), ("Booking", LegalBasis.Contract, null)]);
    }

    [Fact]
    public async Task A_period_can_be_set_in_months_or_years()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings["ServerLogRetention"] = "P6M";
        settings["Retention:0:Period"] = "P5Y";

        // Act
        var profile = await OperatorProfileApp.Start(settings);

        // Assert
        profile.ServerLogRetention.ShouldBe(RetentionPeriod.FromMonths(6));
        profile.Retention.ShouldHaveSingleItem().Period.ShouldBe(RetentionPeriod.FromYears(5));
    }

    [Theory]
    [InlineData("LegalName", "LegalName")]
    [InlineData("PostalAddress", "PostalAddress")]
    [InlineData("Email", "Email")]
    [InlineData("Regions:0", "Regions")]
    [InlineData("Identification:0:Label", "Identification:0:Label")]
    [InlineData("Identification:1:Value", "Identification:1:Value")]
    [InlineData("DataProtectionOfficer:Email", "DataProtectionOfficer:Email")]
    [InlineData("Representative:Name", "Representative:Name")]
    [InlineData("Representative:PostalAddress", "Representative:PostalAddress")]
    [InlineData("Representative:Email", "Representative:Email")]
    [InlineData("SupervisoryAuthorities:0:Name", "SupervisoryAuthorities:0:Name")]
    [InlineData("SupervisoryAuthorities:0:ComplaintAddress", "SupervisoryAuthorities:0:ComplaintAddress")]
    [InlineData("Retention:0:Label", "Retention:0:Label")]
    [InlineData("Retention:0:Period", "Retention:0:Period")]
    [InlineData("LegalBases:0:Feature", "LegalBases:0:Feature")]
    [InlineData("LegalBases:0:Basis", "LegalBases:0:Basis")]
    [InlineData("LegalBases:0:Interest", "LegalBases:0:Interest")]
    [InlineData("Transfers:0:Processor", "Transfers:0:Processor or Region")]
    [InlineData("Transfers:0:Safeguard", "Transfers:0:Safeguard")]
    public async Task A_missing_required_value_stops_the_host_outside_development_and_is_accepted_in_development(string key, string named)
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings[key] = " ";

        // Act
        var start = async () => await OperatorProfileApp.Start(settings);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldHaveSingleItem().ShouldContain($"OperatorProfile:{named} ", StringComparison.Ordinal);
        await OperatorProfileApp.Start(settings, "Development");
    }

    [Fact]
    public async Task A_host_without_any_setting_names_every_required_one()
    {
        // Act
        var start = async () => await OperatorProfileApp.Start([], "Staging");

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldBe(
        [
            "OperatorProfile:LegalName is required.",
            "OperatorProfile:PostalAddress is required.",
            "OperatorProfile:Email is required.",
            "OperatorProfile:Regions needs at least one entry.",
            "OperatorProfile:Regimes needs at least one entry.",
            "OperatorProfile:SupervisoryAuthorities needs at least one entry.",
        ]);
    }

    [Theory]
    [InlineData("Email", "bad-secret")]
    [InlineData("Email", "Bad Secret <bad-secret@tours.example>")]
    [InlineData("DataProtectionOfficer:Email", "bad-secret")]
    [InlineData("Representative:Email", "bad-secret")]
    [InlineData("SupervisoryAuthorities:0:ComplaintAddress", "http://bad-secret.example/")]
    [InlineData("SupervisoryAuthorities:0:ComplaintAddress", "bad-secret")]
    [InlineData("Transfers:0:CopyAddress", "javascript:bad-secret")]
    [InlineData("Transfers:0:Safeguard", "bad-secret")]
    [InlineData("Transfers:0:Safeguard", "1")]
    [InlineData("LegalBases:0:Basis", "bad-secret")]
    [InlineData("LegalBases:1:Feature", "counter")]
    [InlineData("Localized:pt-BR:SupervisoryAuthorities:0:ComplaintAddress", "http://bad-secret.example/")]
    [InlineData("Localized:pt:Transfers:0:CopyAddress", "bad-secret")]
    [InlineData("Localized:pt:Email", "bad-secret@tours.example")]
    [InlineData("Localized:pt:Regions:0", "bad-secret")]
    [InlineData("Localized:pt:Identification:7:Label", "bad-secret")]
    [InlineData("Regimes:0", "bad-secret")]
    [InlineData("ServerLogRetention", "bad-secret")]
    [InlineData("ServerLogRetention", "-1.00:00:00")]
    [InlineData("Retention:0:Period", "00:00:00")]
    [InlineData("Retention:0:Period", "P0M")]
    public async Task An_invalid_value_stops_the_host_in_every_environment_and_is_not_repeated(string key, string value)
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings[key] = value;

        // Act
        var production = async () => await OperatorProfileApp.Start(settings);
        var development = async () => await OperatorProfileApp.Start(settings, "Development");

        // Assert
        var exception = await production.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldHaveSingleItem().ShouldStartWith($"OperatorProfile:{key} must ", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("bad-secret", StringComparison.OrdinalIgnoreCase);
        await development.ShouldThrow<OptionsValidationException>();
    }

    [Fact]
    public async Task A_transfer_that_names_a_processor_and_a_region_stops_the_host()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings["Transfers:0:Region"] = "Southland";

        // Act
        var start = async () => await OperatorProfileApp.Start(settings, "Development");

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldHaveSingleItem().ShouldBe("OperatorProfile:Transfers:0 must name either a Processor or a Region, not both.");
    }

    [Fact]
    public async Task A_declared_processor_outside_the_regions_needs_a_transfer_entry()
    {
        // Arrange
        var covered = OperatorProfileApp.Complete();
        var uncovered = OperatorProfileApp.Complete();
        uncovered["Transfers:0:Processor"] = "Another Processor";

        // Act
        var start = async () => await OperatorProfileApp.Start(uncovered, "Production", Mail);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldHaveSingleItem().ShouldStartWith("OperatorProfile:Transfers has no entry for the declared processor 'Example Mailer'", StringComparison.Ordinal);
        await OperatorProfileApp.Start(covered, "Production", Mail);
        await OperatorProfileApp.Start(uncovered, "Development", Mail);
    }

    [Fact]
    public async Task Server_logs_are_optional()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings.Remove("ServerLogRetention");

        // Act
        var profile = await OperatorProfileApp.Start(settings);

        // Assert
        profile.ServerLogRetention.ShouldBeNull();
    }

    [Fact]
    public async Task Each_text_falls_back_from_the_culture_to_its_parent_and_then_to_the_base()
    {
        // Act
        var profile = await OperatorProfileApp.Start(OperatorProfileApp.Complete());

        // Assert
        var brazilian = profile.For(new CultureInfo("pt-BR"));
        brazilian.Identification.Select(line => (line.Label, line.Value)).ShouldBe([("Número da empresa no Brasil", "12345"), ("Share capital", "1000")]);
        brazilian.PostalAddress.ShouldBe("Rua Exemplo 1");
        brazilian.Retention.ShouldHaveSingleItem().Label.ShouldBe("Pedidos de reserva");
        brazilian.LegalBases[0].Interest.ShouldBe("Saber quais páginas são lidas");
        brazilian.SupervisoryAuthorities.ShouldHaveSingleItem().ComplaintAddress.ShouldBe(new Uri("https://authority.example/pt"));
        brazilian.LegalName.ShouldBe("Example Tours Ltd");
        var portuguese = profile.For(new CultureInfo("pt-PT"));
        portuguese.Identification[0].Label.ShouldBe("Número da empresa");
        portuguese.LegalBases[0].Interest.ShouldBe("Knowing which pages are read");
        profile.For(new CultureInfo("en")).ShouldBeSameAs(profile);
    }

    [Fact]
    public async Task A_blank_override_falls_back()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings["Localized:pt-BR:Identification:0:Label"] = " ";

        // Act
        var profile = await OperatorProfileApp.Start(settings);

        // Assert
        profile.For(new CultureInfo("pt-BR")).Identification[0].Label.ShouldBe("Número da empresa");
    }

    [Fact]
    public async Task A_blank_value_on_a_parent_key_of_an_override_is_not_a_setting()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings["Localized"] = "";
        settings["Localized:pt-BR"] = "";
        settings["Localized:pt-BR:Identification"] = "";
        settings["Localized:pt-BR:Identification:0"] = "";

        // Act
        var profile = await OperatorProfileApp.Start(settings);

        // Assert
        profile.For(new CultureInfo("pt-BR")).Identification[0].Label.ShouldBe("Número da empresa no Brasil");
    }

    [Fact]
    public async Task An_override_section_that_is_not_named_after_a_culture_stops_the_host()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        settings["Localized:not a culture:PostalAddress"] = "bad-secret";

        // Act
        var start = async () => await OperatorProfileApp.Start(settings, "Development");

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldHaveSingleItem().ShouldBe("OperatorProfile:Localized:not a culture must be named after a culture such as 'pt-BR' or 'pt'.");
    }

    [Fact]
    public async Task An_active_feature_that_needs_no_consent_needs_a_legal_basis()
    {
        // Arrange
        var settings = OperatorProfileApp.Complete();
        var uncovered = new ProcessingDeclaration("Sign-in", "Keeps the visitor signed in.", ConsentCategory.StrictlyNecessary);
        var covered = new ProcessingDeclaration("Booking", "Takes a booking.", ConsentCategory.StrictlyNecessary);

        // Act
        var start = async () => await OperatorProfileApp.Start(settings, "Production", uncovered, covered, Mail);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Failures.ShouldHaveSingleItem().ShouldBe("OperatorProfile:LegalBases has no entry for the declared feature 'Sign-in', whose processing needs no consent.");
        await OperatorProfileApp.Start(settings, "Production", covered, Mail);
        await OperatorProfileApp.Start(settings, "Development", uncovered);
    }
}
