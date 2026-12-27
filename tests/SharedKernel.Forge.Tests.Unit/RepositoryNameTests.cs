namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Tests the check of the <c>owner/name</c> form that becomes part of request addresses.</summary>
public sealed class RepositoryNameTests
{
    [Theory]
    [InlineData("owner/name", "owner", "name")]
    [InlineData("my-org.x/repo_1.v2", "my-org.x", "repo_1.v2")]
    public void Owner_and_name_are_split(string repository, string expectedOwner, string expectedName)
    {
        // Act
        var parsed = RepositoryName.TryParse(repository, out var owner, out var name);

        // Assert
        parsed.ShouldBeTrue();
        owner.ShouldBe(expectedOwner);
        name.ShouldBe(expectedName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("owner")]
    [InlineData("/name")]
    [InlineData("owner/")]
    [InlineData("owner/name/extra")]
    [InlineData("../name")]
    [InlineData("owner/..")]
    [InlineData("owner/.")]
    [InlineData("owner/name?x=1")]
    [InlineData("owner/na me")]
    [InlineData("owner/n%2Fame")]
    [InlineData("ówner/name")]
    public void Anything_else_is_rejected_with_empty_parts(string repository)
    {
        // Act
        var parsed = RepositoryName.TryParse(repository, out var owner, out var name);

        // Assert
        parsed.ShouldBeFalse();
        owner.ShouldBeEmpty();
        name.ShouldBeEmpty();
    }

    [Fact]
    public void A_null_repository_is_rejected()
    {
        // Act
        Action parse = () => _ = RepositoryName.TryParse(null!, out _, out _);

        // Assert
        parse.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void Parse_returns_the_owner_and_the_name()
    {
        // Act
        var (owner, name) = RepositoryName.Parse("owner/name", "repository");

        // Assert
        owner.ShouldBe("owner");
        name.ShouldBe("name");
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("owner/..")]
    [InlineData("owner/name?x=1")]
    public void Parse_rejects_anything_else_with_one_argument_exception(string repository)
    {
        // Act
        Action parse = () => _ = RepositoryName.Parse(repository, "repo");

        // Assert
        var exception = parse.ShouldThrow<ArgumentException>();
        exception.ShouldNotBeOfType<ArgumentNullException>();
        exception.ParamName.ShouldBe("repo");
        exception.Message.ShouldBe("The repository must be owner/name, each part of ASCII letters, digits, '-', '.', and '_', and neither part '.' nor '..'. (Parameter 'repo')");
    }

    [Fact]
    public void Parse_rejects_a_null_repository_by_its_parameter_name()
    {
        // Act
        Action parse = () => _ = RepositoryName.Parse(null!, "repo");

        // Assert
        parse.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("repo");
    }

    [Theory]
    [InlineData("owner/name", ForgeKind.GitHub)]
    [InlineData("my-org/repo_1.v2", ForgeKind.GitHub)]
    [InlineData("my_org.x/repo_1.v2", ForgeKind.Forgejo)]
    public void A_repository_that_the_forge_can_hold_is_valid(string repository, ForgeKind forge)
    {
        // Act
        var isValid = RepositoryName.IsValid(repository, forge);

        // Assert
        isValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("my_org/name", ForgeKind.GitHub)]
    [InlineData("my.org/name", ForgeKind.GitHub)]
    [InlineData("-org/name", ForgeKind.GitHub)]
    [InlineData("org-/name", ForgeKind.GitHub)]
    [InlineData("my--org/name", ForgeKind.GitHub)]
    [InlineData("a234567890123456789012345678901234567890/name", ForgeKind.GitHub)]
    [InlineData("owner/..", ForgeKind.GitHub)]
    [InlineData("owner", ForgeKind.GitHub)]
    [InlineData("owner/name/extra", ForgeKind.Forgejo)]
    [InlineData("../name", ForgeKind.Forgejo)]
    public void A_repository_that_the_forge_cannot_hold_is_not_valid(string repository, ForgeKind forge)
    {
        // Act
        var isValid = RepositoryName.IsValid(repository, forge);

        // Assert
        isValid.ShouldBeFalse();
    }

    [Fact]
    public void A_github_name_longer_than_100_characters_is_not_valid()
    {
        // Arrange
        var repository = "owner/" + new string('n', 101);

        // Act
        var onGitHub = RepositoryName.IsValid(repository, ForgeKind.GitHub);
        var onForgejo = RepositoryName.IsValid(repository, ForgeKind.Forgejo);

        // Assert
        onGitHub.ShouldBeFalse();
        onForgejo.ShouldBeTrue("only GitHub's limit is known to this type");
    }

    [Theory]
    [InlineData("owner", ForgeKind.GitHub, true)]
    [InlineData("my_org", ForgeKind.GitHub, false)]
    [InlineData("", ForgeKind.GitHub, false)]
    [InlineData("my_org.x", ForgeKind.Forgejo, true)]
    [InlineData("..", ForgeKind.Forgejo, false)]
    [InlineData("", ForgeKind.Forgejo, false)]
    [InlineData("a/b", ForgeKind.Forgejo, false)]
    public void An_owner_is_checked_by_the_rule_of_its_forge(string owner, ForgeKind forge, bool expected)
    {
        // Act
        var isValid = RepositoryName.IsValidOwner(owner, forge);

        // Assert
        isValid.ShouldBe(expected);
    }

    [Fact]
    public void Parse_for_a_forge_returns_the_owner_and_the_name()
    {
        // Act
        var (owner, name) = RepositoryName.Parse("my-org/repo_1", ForgeKind.GitHub, "repository");

        // Assert
        owner.ShouldBe("my-org");
        name.ShouldBe("repo_1");
    }

    [Fact]
    public void Parse_for_a_forge_rejects_what_the_forge_cannot_hold_by_the_parameter_name()
    {
        // Act
        Action parse = () => _ = RepositoryName.Parse("my_org/name", ForgeKind.GitHub, "repo");

        // Assert
        var exception = parse.ShouldThrow<ArgumentException>();
        exception.ParamName.ShouldBe("repo");
        exception.Message.ShouldBe("The repository must be an owner/name that GitHub can hold. (Parameter 'repo')");
    }
}
