using SharedKernel.ConfigurationFiles.Yaml;

namespace SharedKernel.Custody.Tests.Component;

/// <summary>Proves the one root check of every versioned declaration: exact keys and the plain scalar <c>version: 1</c>.</summary>
public sealed class DeclarationRootTests
{
    [Fact]
    public void A_version_one_root_with_the_declared_keys_returns_every_field()
    {
        // Act
        var root = DeclarationRoot.Read(YamlDocument.Read("version: 1\nname: alpha\nnote: kept\n"), ["name"], ["note", "extra"]);

        // Assert
        root.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["name", "note", "version"]);
    }

    [Theory]
    [InlineData("version: 2\nname: alpha\n")]
    [InlineData("version: '1'\nname: alpha\n")]
    [InlineData("version: !!int 1\nname: alpha\n")]
    public void Any_other_version_is_refused(string text)
    {
        // Act
        var read = () => DeclarationRoot.Read(YamlDocument.Read(text), ["name"], []);

        // Assert
        read.ShouldThrow<FormatException>().Message.ShouldBe("Only version 1 is supported.");
    }

    [Theory]
    [InlineData("version: 1\n")]
    [InlineData("version: 1\nname: alpha\nunknown: x\n")]
    [InlineData("name: alpha\n")]
    public void A_root_without_exactly_the_declared_keys_is_refused(string text)
    {
        // Act
        var read = () => DeclarationRoot.Read(YamlDocument.Read(text), ["name"], []);

        // Assert
        read.ShouldThrow<FormatException>();
    }

    [Fact]
    public void The_refusal_names_the_supported_version()
    {
        // Act, Assert
        DeclarationRoot.Refused().Message.ShouldBe("Only version 1 is supported.");
    }
}
