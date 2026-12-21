namespace SharedKernel.Custody.Tests.Component;

/// <summary>Proves that the credentials document is validated completely and names only sources, never values.</summary>
public sealed class CredentialMapTests
{
    [Fact]
    public async Task Each_kind_of_source_is_read()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, "\uFEFFversion: 1\ncredentials:\n  FIXTURE_A:\n    secret: secrets/app.sops.yaml#a.b[0]\n  FIXTURE_B:\n    secret: secrets/app.sops.yaml#c\n    revision: HEAD~1\n    optional: true\n  FIXTURE_C:\n    env: FIXTURE_OTHER\n", TestContext.Current.CancellationToken);

        // Act
        var map = await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        map.Sources.Keys.ShouldBe(["FIXTURE_A", "FIXTURE_B", "FIXTURE_C"]);
        map.Sources["FIXTURE_A"].Secret!.ToString().ShouldBe("secrets/app.sops.yaml#a.b[0]");
        map.Sources["FIXTURE_A"].Revision.ShouldBeNull();
        map.Sources["FIXTURE_A"].Optional.ShouldBeFalse();
        map.Sources["FIXTURE_B"].Revision.ShouldBe("HEAD~1");
        map.Sources["FIXTURE_B"].Optional.ShouldBeTrue();
        map.Sources["FIXTURE_C"].Environment.ShouldBe("FIXTURE_OTHER");
    }

    [Fact]
    public async Task A_policy_is_a_relative_path_of_the_site_declaration()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, "version: 1\npolicy: declarations/site.yml\n", TestContext.Current.CancellationToken);

        // Act
        var map = await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        map.Policy.ToString().ShouldBe("declarations/site.yml");
        map.Sources.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_document_without_credentials_is_valid_and_maps_nothing()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");

        // Act
        await File.WriteAllTextAsync(path, "version: 1\n", TestContext.Current.CancellationToken);
        var map = await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        map.Sources.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("version: 2\n")]
    [InlineData("version: 1\nextra: 1\n")]
    [InlineData("version: 1\ncredentials: [a]\n")]
    [InlineData("version: 1\ncredentials:\n  A=B:\n    env: X\n")]
    [InlineData("version: 1\ncredentials:\n  A B:\n    env: X\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    env: X\n  FIXTURE_A:\n    env: Y\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A: {}\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    env: X\n    secret: a.sops.yaml#k\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    env: X\n    revision: HEAD\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: plain.yaml#k\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: a.sops.yaml\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: ../a.sops.yaml#k\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: a.sops.yaml#k\n    revision: -p\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: a.sops.yaml#k\n    revision: 'a b'\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: a.sops.yaml#k\n    optional: maybe\n")]
    [InlineData("version: 1\ncredentials:\n  FIXTURE_A:\n    secret: a.sops.yaml#k\n    value: hunter2\n")]
    [InlineData("version: 1\npolicy: ../site.yml\n")]
    [InlineData("version: 1\npolicy: /site.yml\n")]
    public async Task An_invalid_document_is_refused(string document)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, document, TestContext.Current.CancellationToken);

        // Act
        Func<Task> read = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<FormatException>();
    }

    [Fact]
    public async Task An_oversized_document_is_refused()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, "version: 1\n" + new string('#', 70_000), TestContext.Current.CancellationToken);

        // Act
        Func<Task> read = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<FormatException>();
    }

    /// <summary>Gets each invalid document with the start of the message that it is refused with.</summary>
    public static TheoryData<string, string> Messages => new()
    {
        { "version: 2\n", "Only version 1 is supported." },
        { "version: 1\ncredentials: [a]\n", "credentials must be a mapping." },
        { "version: 1\ncredentials:\n  A B:\n    env: X\n", "A credential name must be unique" },
        { "version: 1\ncredentials:\n  A:\n    env: X\n    secret: a.sops.yaml#k\n", "A credential names exactly one of env and secret" },
        { "version: 1\ncredentials:\n  A:\n    secret: a.yaml#k\n", "A secret is '<file>#<key path>'" },
        { "version: 1\ncredentials:\n  A:\n    secret: a.sops.yaml#k\n    revision: -p\n", "A revision is a plain revision name" },
        { "version: 1\ncredentials:\n  A_*:\n    secret: a.sops.yaml#{name}.{name}\n", "A prefix secret is '<file>#<key path>' with {name} once" },
        { "version: 1\ncredentials:\n  A_*:\n    secret: a.sops.yaml#{name}\n  A_*:\n    secret: a.sops.yaml#{name}\n", "A credential prefix is unique" },
        { "version: 1\ncredentials:\n  A-B*:\n    secret: a.sops.yaml#{name}\n", "A credential prefix is unique" },
        { "version: 1\npolicy: ../x.yml\n", "policy is a relative path of the site declaration inside the store." },
        { "version: 1\ncredentials:\n  " + new string('A', 129) + ":\n    env: X\n", "A credential name must be unique" },
        { "version: 1\ncredentials:\n  A:\n    secret: a.sops.yaml#k\n    revision: " + new string('a', 201) + "\n", "A revision is a plain revision name" },
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task Each_kind_of_invalid_document_has_its_own_message(string document, string message)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, document, TestContext.Current.CancellationToken);

        // Act
        Func<Task> read = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        var messageException = await read.ShouldThrow<FormatException>();
        messageException.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("HEAD@{1}")]
    [InlineData("refs/tags/v1.0+x,y^~2")]
    [InlineData("feature_branch-2")]
    public async Task A_plain_revision_name_is_accepted(string revision)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");

        // Act
        await File.WriteAllTextAsync(path, "version: 1\ncredentials:\n  A:\n    secret: a.sops.yaml#k\n    revision: '" + revision + "'\n", TestContext.Current.CancellationToken);
        var map = await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        map.Sources["A"].Revision.ShouldBe(revision);
    }

    [Fact]
    public async Task A_revision_and_a_name_at_the_limit_are_accepted_and_an_oversized_document_is_refused()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, "version: 1\ncredentials:\n  " + new string('A', 128) + ":\n    secret: a.sops.yaml#k\n    revision: " + new string('a', 200) + "\n", TestContext.Current.CancellationToken);
        var map = await CredentialMap.Read(path, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, "version: 1\n#" + new string('x', 70_000), TestContext.Current.CancellationToken);

        // Act
        Func<Task> oversized = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        map.Sources.ShouldHaveSingleItem();
        var oversizedException = await oversized.ShouldThrow<FormatException>();
        oversizedException.Message.ShouldBe("The credentials document is larger than 64 KiB.");
    }

    [Fact]
    public async Task A_document_that_is_not_valid_utf8_is_refused()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllBytesAsync(path, [.. "version: 1\n# "u8.ToArray(), 0xC3, 0x28, 0x0A], TestContext.Current.CancellationToken);

        // Act
        Func<Task> read = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Assert
        var encodingException = await read.ShouldThrow<FormatException>();
        encodingException.Message.ShouldBe("The credentials document is not valid UTF-8.");
    }

    [Fact]
    public async Task A_prefix_entry_keeps_its_revision_and_optional_flag_and_a_bare_star_is_not_a_prefix()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, "version: 1\ncredentials:\n  P_*:\n    secret: a.sops.yaml#p_{name}\n    revision: HEAD\n    optional: true\n", TestContext.Current.CancellationToken);
        var map = await CredentialMap.Read(path, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, "version: 1\ncredentials:\n  '*':\n    secret: a.sops.yaml#p_{name}\n", TestContext.Current.CancellationToken);
        Func<Task> bare = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Act
        var pattern = map.Patterns!["P_"];

        // Assert
        pattern.Revision.ShouldBe("HEAD");
        pattern.Optional.ShouldBeTrue();
        await bare.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData(127, true)]
    [InlineData(128, false)]
    public async Task A_prefix_with_its_asterisk_is_at_most_128_characters(int letters, bool allowed)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "credentials.yml");
        await File.WriteAllTextAsync(path, "version: 1\ncredentials:\n  " + new string('P', letters) + "*:\n    secret: a.sops.yaml#p_{name}\n", TestContext.Current.CancellationToken);
        Func<Task> read = async () => await CredentialMap.Read(path, TestContext.Current.CancellationToken);

        // Act
        if (allowed)
        {
            await read();
        }
        else
        {
            await read.ShouldThrow<FormatException>();
        }
    }
}
