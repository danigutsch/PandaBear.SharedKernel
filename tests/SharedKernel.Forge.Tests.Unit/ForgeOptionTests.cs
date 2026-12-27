using SharedKernel.CommandLine.Tests.Unit;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Tests the shared <c>--forge</c> option.</summary>
public sealed class ForgeOptionTests
{
    [Theory]
    [InlineData("github", ForgeKind.GitHub, "https://github.com/")]
    [InlineData("GitHub", ForgeKind.GitHub, "https://github.com/")]
    [InlineData("https://github.com", ForgeKind.GitHub, "https://github.com/")]
    [InlineData("https://codeberg.org", ForgeKind.Forgejo, "https://codeberg.org/")]
    [InlineData("https://forge.example/sub/path/", ForgeKind.Forgejo, "https://forge.example/sub/path/")]
    public void A_forge_name_or_a_secure_HTTP_address_is_accepted(string value, ForgeKind kind, string server)
    {
        // Arrange
        var option = new ForgeOption("Forge.");

        // Act
        var result = CommandParsing.Parse([option], "--forge", value);

        // Assert
        result.Errors.ShouldBeEmpty();
        var forge = result.GetValue(option).ShouldNotBeNull();
        forge.Kind.ShouldBe(kind);
        forge.Server.ShouldBe(new Uri(server));
    }

    [Theory]
    [InlineData("")]
    [InlineData("forgejo")]
    [InlineData("codeberg.org")]
    [InlineData("http://codeberg.org")]
    [InlineData("https://user@codeberg.org")]
    [InlineData("https://codeberg.org/?a=1")]
    [InlineData("https://codeberg.org/#top")]
    [InlineData("https://github.com/owner/name")]
    [InlineData("https://github.com:8443")]
    public void Anything_else_is_a_parse_error(string value)
    {
        // Arrange
        var option = new ForgeOption("Forge.");

        // Act
        var result = CommandParsing.Parse([option], "--forge", value);

        // Assert
        result.ShouldFailWith(ForgeOption.InvalidMessage);
    }

    [Theory]
    [InlineData("github", ForgeKind.Forgejo, "--forge names a GitHub forge, and this command works only on Forgejo.")]
    [InlineData("https://codeberg.org", ForgeKind.GitHub, "--forge names a Forgejo forge, and this command works only on GitHub.")]
    public void A_forge_of_a_kind_that_the_command_does_not_work_on_is_a_parse_error(string value, ForgeKind supported, string message)
    {
        // Arrange
        var option = new ForgeOption("Forge.", supported);

        // Act
        var result = CommandParsing.Parse([option], "--forge", value);

        // Assert
        result.ShouldFailWith(message);
    }

    [Fact]
    public void A_required_forge_that_is_not_given_is_a_parse_error_that_names_the_option()
    {
        // Arrange
        var option = new ForgeOption("Forge.") { Required = true };

        // Act
        var result = CommandParsing.Parse([option]);

        // Assert
        result.ShouldFailWith("Option '--forge' is required.");
    }

    [Fact]
    public void The_option_is_named_forge_has_no_default_and_keeps_the_description()
    {
        // Act
        var option = new ForgeOption("Forge.");

        // Assert
        option.Name.ShouldBe("--forge");
        option.HelpName.ShouldBe("github|url");
        option.Description.ShouldBe("Forge.");
        option.Required.ShouldBeFalse();
        option.HasDefaultValue.ShouldBeFalse("no forge is a silent default");
    }
}
