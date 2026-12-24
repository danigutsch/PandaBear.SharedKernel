using System.Globalization;

namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Tests which processors an operator profile takes for a transfer, and which configured safeguard, legal basis and culture it finds.</summary>
public sealed class OperatorProfileTests
{
    private static readonly ProcessorDeclaration Mailer = new("Example Mailer", "Northland", selfHosted: false);

    [Theory]
    [InlineData("Northland", false, false)]
    [InlineData("NORTHLAND", false, false)]
    [InlineData("Southland", false, true)]
    [InlineData("Southland", true, false)]
    public void Only_a_processor_of_another_party_outside_the_regions_is_a_transfer(string region, bool selfHosted, bool expected)
    {
        // Arrange
        var profile = new OperatorProfile { Regions = { "Westland", "Northland" } };

        // Act
        var transfer = profile.IsTransfer(new ProcessorDeclaration("Example Mailer", region, selfHosted));

        // Assert
        transfer.ShouldBe(expected);
    }

    [Fact]
    public void A_transfer_that_names_the_processor_wins_over_one_that_names_its_region()
    {
        // Arrange
        var byRegion = new DataTransfer { Region = "Northland" };
        var byName = new DataTransfer { Processor = "Example Mailer" };
        var profile = new OperatorProfile { Transfers = { byRegion, byName } };

        // Act
        var named = profile.FindTransfer(Mailer);
        var regional = profile.FindTransfer(new ProcessorDeclaration("Other", "Northland", selfHosted: false));
        var none = profile.FindTransfer(new ProcessorDeclaration("Other", "Southland", selfHosted: false));

        // Assert
        named.ShouldBeSameAs(byName);
        regional.ShouldBeSameAs(byRegion);
        none.ShouldBeNull();
    }

    [Fact]
    public void One_transfer_covers_every_declaration_of_a_recipient_and_an_entry_for_the_declared_name_wins()
    {
        // Arrange
        var mailing = new ProcessorDeclaration("Example Mailer", "Northland", selfHosted: false);
        var reports = new ProcessorDeclaration("Example Mailer Reports", "Southland", selfHosted: false) { Recipient = "Example Mailer" };
        var byRecipient = new DataTransfer { Processor = "example mailer" };
        var byName = new DataTransfer { Processor = "Example Mailer Reports" };

        // Act
        var covered = new[] { mailing, reports }.Select(new OperatorProfile { Transfers = { byRecipient } }.FindTransfer).ToArray();
        var named = new OperatorProfile { Transfers = { byRecipient, byName } }.FindTransfer(reports);

        // Assert
        covered.ShouldBe([byRecipient, byRecipient]);
        named.ShouldBeSameAs(byName);
    }

    [Theory]
    [InlineData("pt-BR", "Brazilian")]
    [InlineData("pt-PT", "Portuguese")]
    [InlineData("pt", "Portuguese")]
    [InlineData("en-GB", "Base")]
    [InlineData("", "Base")]
    public void A_culture_gets_its_own_profile_then_that_of_its_parent_then_the_base(string culture, string expected)
    {
        // Arrange
        var profile = new OperatorProfile
        {
            PostalAddress = "Base",
            Localized = { ["pt-br"] = new OperatorProfile { PostalAddress = "Brazilian" }, ["pt"] = new OperatorProfile { PostalAddress = "Portuguese" } },
        };

        // Act
        var localized = profile.For(new CultureInfo(culture));

        // Assert
        localized.PostalAddress.ShouldBe(expected);
    }

    [Fact]
    public void A_legal_basis_is_found_by_the_feature_without_regard_to_case()
    {
        // Arrange
        var statement = new LegalBasisStatement { Feature = "Consent", Basis = LegalBasis.LegalObligation };
        var profile = new OperatorProfile { LegalBases = { statement } };

        // Act
        var found = profile.FindLegalBasis("consent");
        var none = profile.FindLegalBasis("Another");

        // Assert
        found.ShouldBeSameAs(statement);
        none.ShouldBeNull();
    }

    [Fact]
    public void A_missing_argument_is_refused()
    {
        // Arrange
        var profile = new OperatorProfile();

        // Act
        Action localize = () => profile.For(null!);
        Action basis = () => profile.FindLegalBasis(" ");
        Action ask = () => profile.IsTransfer(null!);
        var find = () => profile.FindTransfer(null!);

        // Assert
        localize.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("culture");
        basis.ShouldThrow<ArgumentException>().ParamName.ShouldBe("feature");
        ask.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("processor");
        find.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("processor");
    }
}
