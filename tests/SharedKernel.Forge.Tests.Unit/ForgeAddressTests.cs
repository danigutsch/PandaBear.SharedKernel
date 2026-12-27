namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Tests the forge address, which names a forge by its kind and the address of its web interface.</summary>
public sealed class ForgeAddressTests
{
    [Fact]
    public void GitHub_is_one_address()
    {
        // Act
        var parsed = ForgeAddress.TryParse("https://GitHub.com/", out var forge);

        // Assert
        parsed.ShouldBeTrue();
        forge.ShouldBe(ForgeAddress.GitHub);
        ForgeAddress.GitHub.Kind.ShouldBe(ForgeKind.GitHub);
        ForgeAddress.GitHub.Server.ShouldBe(new Uri("https://github.com/"));
    }

    [Fact]
    public void Any_other_secure_HTTP_address_is_a_forgejo_instance_that_keeps_its_path()
    {
        // Act
        var forge = ForgeAddress.FromServer(new Uri("https://forge.example:8443/git/"));

        // Assert
        var instance = forge.ShouldNotBeNull();
        instance.Kind.ShouldBe(ForgeKind.Forgejo);
        instance.Server.ShouldBe(new Uri("https://forge.example:8443/git/"));
    }

    [Theory]
    [InlineData("http://forge.example")]
    [InlineData("https://user:secret@forge.example")]
    [InlineData("https://forge.example/?a=1")]
    [InlineData("https://forge.example/#top")]
    [InlineData("https://github.com/owner")]
    public void An_address_that_is_not_plain_and_secure_names_no_forge(string server)
    {
        // Act
        var forge = ForgeAddress.FromServer(new Uri(server));

        // Assert
        forge.ShouldBeNull();
    }

    [Fact]
    public void A_relative_address_names_no_forge()
    {
        // Act
        var forge = ForgeAddress.FromServer(new Uri("owner/name", UriKind.Relative));

        // Assert
        forge.ShouldBeNull();
    }

    [Theory]
    [InlineData("github", "github")]
    [InlineData("https://github.com", "github")]
    [InlineData("https://codeberg.org", "https://codeberg.org/")]
    public void The_text_of_a_forge_is_a_value_that_parses_to_the_same_forge(string value, string expected)
    {
        // Arrange
        ForgeAddress.TryParse(value, out var forge).ShouldBeTrue();

        // Act
        var text = forge.ShouldNotBeNull().ToString();

        // Assert
        text.ShouldBe(expected);
        ForgeAddress.TryParse(text, out var again).ShouldBeTrue();
        again.ShouldBe(forge);
    }

    [Fact]
    public void Null_is_rejected()
    {
        // Act
        Action parse = () => _ = ForgeAddress.TryParse(null!, out _);
        Action read = () => _ = ForgeAddress.FromServer(null!);

        // Assert
        parse.ShouldThrow<ArgumentNullException>();
        read.ShouldThrow<ArgumentNullException>();
    }
}
