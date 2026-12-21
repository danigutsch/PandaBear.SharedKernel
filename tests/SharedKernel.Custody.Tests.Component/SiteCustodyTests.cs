namespace SharedKernel.Custody.Tests.Component;

/// <summary>Proves how a credential name is resolved: the environment first, then its mapped source, and only when a command asks.</summary>
[Collection(CredentialEnvironmentGroup.Name)]
public sealed class SiteCustodyTests
{
    private const string Map = """
        version: 1
        credentials:
          FIXTURE_TOKEN:
            secret: secrets/app.sops.yaml#service.token
          FIXTURE_OTHER:
            secret: secrets/app.sops.yaml#service.other
          FIXTURE_ALIAS:
            env: FIXTURE_ALIAS_SOURCE
          FIXTURE_PREVIOUS:
            secret: secrets/app.sops.yaml#service.token
            revision: HEAD
            optional: true
          FIXTURE_LATER:
            secret: secrets/later.sops.yaml#service.token
            optional: true
        """;

    private const string App = "service:\n  token: fixture-current\n  other: fixture-other\n";

    [Fact]
    public async Task A_name_that_the_environment_sets_wins_and_the_store_is_never_asked()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", App);
        using var variable = new ScopedEnvironmentVariable("FIXTURE_TOKEN", "fixture-operator");

        // Act
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_TOKEN").ShouldBe("fixture-operator");

        store.Sops.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_mapped_name_is_decrypted_once_when_asked_and_nothing_else_is()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", App);
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        var first = SiteCustody.Read("FIXTURE_TOKEN");

        // Act
        var second = SiteCustody.Read("FIXTURE_TOKEN");

        // Assert
        first.ShouldBe("fixture-current");
        second.ShouldBe("fixture-current");
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe("secrets/app.sops.yaml#service.token");
    }

    [Fact]
    public async Task A_name_the_map_does_not_hold_keeps_its_environment_value_or_none()
    {
        // Arrange
        using var store = new CustodyStore();
        using var variable = new ScopedEnvironmentVariable("FIXTURE_UNMAPPED", "fixture-plain");

        // Act
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_UNMAPPED").ShouldBe("fixture-plain");
        SiteCustody.Read("FIXTURE_NOT_SET").ShouldBeNull();
        store.Sops.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_a_run_a_name_is_read_from_the_environment_only()
    {
        // Arrange
        using var variable = new ScopedEnvironmentVariable("FIXTURE_PLAIN", "fixture-plain");

        // Act, Assert
        SiteCustody.Read("FIXTURE_PLAIN").ShouldBe("fixture-plain");
        SiteCustody.Read("FIXTURE_NOT_SET").ShouldBeNull();
        SiteCustody.ActiveStore.ShouldBeNull();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task An_environment_alias_reads_the_other_variable()
    {
        // Arrange
        using var store = new CustodyStore();
        using var variable = new ScopedEnvironmentVariable("FIXTURE_ALIAS_SOURCE", "fixture-aliased");

        // Act
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_ALIAS").ShouldBe("fixture-aliased");
    }

    [Fact]
    public async Task A_revision_source_reads_the_ciphertext_at_that_revision_and_leaves_no_copy_behind()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", App);
        store.Git.Commit("HEAD", "secrets/app.sops.yaml", "service:\n  token: fixture-earlier\n");
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Act
        var previous = SiteCustody.Read("FIXTURE_PREVIOUS");

        // Assert
        previous.ShouldBe("fixture-earlier");
        store.Git.Requests.Select(static request => request[0]).ShouldBe(["ls-tree", "show"]);
        store.Git.Requests[0].ShouldContain("HEAD");
        store.Git.Requests[1].ShouldContain("HEAD:./secrets/app.sops.yaml");
    }

    [Fact]
    public async Task An_optional_source_that_is_absent_is_skipped_and_a_required_one_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();

        // Act
        var custody = await store.Prepare(Map + "\n  FIXTURE_REQUIRED:\n    secret: secrets/later.sops.yaml#service.token\n");
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_LATER").ShouldBeNull();
        SiteCustody.Read("FIXTURE_PREVIOUS").ShouldBeNull();
        Action read = () => SiteCustody.Read("FIXTURE_REQUIRED");
        var refused = read.ShouldThrow<CustodyRefusalException>();

        refused.Message.ShouldBe("Credential FIXTURE_REQUIRED has no value in its source.");
        store.Sops.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_key_that_the_file_lacks_counts_as_absent()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/later.sops.yaml", "service:\n  other: fixture-other\n");

        // Act
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_LATER").ShouldBeNull();
    }

    [Fact]
    public async Task A_file_that_exists_but_cannot_be_read_is_refused_even_when_the_source_is_optional()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/later.sops.yaml", FakeSopsTool.Unreadable + "\n");
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Act
        Action read = () => SiteCustody.Read("FIXTURE_LATER");

        // Assert
        read.ShouldThrow<CustodyRefusalException>().Message
            .ShouldBe("Credential FIXTURE_LATER: An encrypted file exists but cannot be decrypted with the supplied identity.");
    }

    [Fact]
    public async Task An_empty_value_counts_as_absent()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/later.sops.yaml", "service:\n  token: ''\n");

        // Act
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_LATER").ShouldBeNull();
    }

    [Fact]
    public async Task A_value_with_a_null_character_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/later.sops.yaml", "service:\n  token: \"a\\0b\"\n");
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Act
        Action read = () => SiteCustody.Read("FIXTURE_LATER");

        // Assert
        read.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("Credential FIXTURE_LATER holds a value that cannot be used.");
    }

    [Fact]
    public async Task A_missing_identity_or_program_is_refused_by_name()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", App);
        var custody = await store.Prepare(Map, withIdentity: false);
        using var withoutIdentity = custody.Enter();

        Action read = () => SiteCustody.Read("FIXTURE_TOKEN");

        // Act
        var message = read.ShouldThrow<CustodyRefusalException>().Message;

        // Assert
        message.ShouldBe("Credential FIXTURE_TOKEN: Supply --credentials-identity, the age identity file of the site's encrypted files.");
        store.Sops.Asked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_revision_that_git_does_not_know_is_refused()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Git.UnknownRevisions.Add("HEAD");
        var custody = await store.Prepare(Map);
        using var scope = custody.Enter();

        // Act
        Action read = () => SiteCustody.Read("FIXTURE_PREVIOUS");

        // Assert
        read.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("Credential FIXTURE_PREVIOUS: git could not read the revision.");
    }

    [Fact]
    public async Task A_run_ends_when_its_scope_is_disposed()
    {
        // Arrange
        using var store = new CustodyStore();
        store.Write("secrets/app.sops.yaml", App);

        // Act
        var custody = await store.Prepare(Map);

        // Assert
        using (custody.Enter())
        {
            SiteCustody.ActiveStore.ShouldNotBeNull();
        }

        SiteCustody.ActiveStore.ShouldBeNull();
        SiteCustody.Read("FIXTURE_TOKEN").ShouldBeNull();
    }

    [Fact]
    public void Without_a_custody_a_credential_is_the_environment_variable_and_an_empty_one_stays_empty()
    {
        // Arrange
        using var variable = new ScopedEnvironmentVariable("FIXTURE_PLAIN_ONLY", "fixture-plain");
        using var empty = new ScopedEnvironmentVariable("FIXTURE_EMPTY_ONLY", "");

        // Act, Assert
        SiteCustody.Read("FIXTURE_PLAIN_ONLY").ShouldBe("fixture-plain");
        string.IsNullOrEmpty(SiteCustody.Read("FIXTURE_EMPTY_ONLY")).ShouldBeTrue();
        SiteCustody.Read("FIXTURE_NEVER_SET").ShouldBeNull();
    }

    [Fact]
    public async Task An_empty_environment_value_does_not_win_over_the_store()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        using var empty = new ScopedEnvironmentVariable("FIXTURE_TOKEN", "");

        // Act
        var custody = await site.Prepare("version: 1\ncredentials:\n  FIXTURE_TOKEN:\n    secret: secrets/app.sops.yaml#service.token\n");
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_TOKEN").ShouldBe("fixture-current");
    }

    [Fact]
    public async Task A_roster_file_without_a_store_is_refused_with_its_own_message_and_a_relative_path_is_required()
    {
        // Arrange
        using var site = new CustodyStore();
        Func<string> withoutCustody = static () => SiteCustody.ReadPlain("rows.yaml");
        var first = withoutCustody.ShouldThrow<CustodyRefusalException>();
        var custody = await site.Prepare();
        using var scope = custody.Enter();

        // Act
        Func<string> absolute = static () => SiteCustody.ReadPlain("/etc/hostname");

        // Assert
        first.Message.ShouldBe("A roster needs --credentials, whose directory is the site store.");
        absolute.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("A roster file is a relative path inside the site store.");
    }

    [Fact]
    public async Task A_prefix_matches_only_longer_names_and_other_characters_are_never_made_into_a_key()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "p_a-b: dashed\np_x: plain\n");
        var custody = await site.Prepare("version: 1\ncredentials:\n  P_*:\n    secret: secrets/app.sops.yaml#p_{name}\n    optional: true\n");
        using var scope = custody.Enter();
        Func<string?> dotted = static () => SiteCustody.Read("P_a.b");
        Func<string?> spaced = static () => SiteCustody.Read("P_a b");

        // Act, Assert
        SiteCustody.Read("P_").ShouldBeNull();
        SiteCustody.Read("P_a-b").ShouldBe("dashed");
        SiteCustody.Read("P_x").ShouldBe("plain");
        dotted.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("Credential P_a.b: the name does not make a valid encrypted key.");
        spaced.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("Credential P_a b: the name does not make a valid encrypted key.");
    }

    [Fact]
    public async Task An_unmapped_name_with_an_empty_variable_stays_empty_inside_a_custody()
    {
        // Arrange
        using var site = new CustodyStore();
        using var empty = new ScopedEnvironmentVariable("FIXTURE_UNMAPPED_EMPTY", "");

        // Act
        var custody = await site.Prepare("version: 1\ncredentials:\n  FIXTURE_OTHER:\n    env: FIXTURE_OTHER_ENV\n");
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("FIXTURE_UNMAPPED_EMPTY").ShouldBe("");
    }

    [Theory]
    [InlineData(1_048_576, true)]
    [InlineData(1_048_577, false)]
    public async Task A_roster_file_is_at_most_one_mebibyte(int size, bool allowed)
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("big.yaml", new string('x', size));
        var custody = await site.Prepare();
        using var scope = custody.Enter();

        // Act
        Func<string> read = static () => SiteCustody.ReadPlain("big.yaml");

        // Assert
        if (allowed)
        {
            read().Length.ShouldBe(size);
        }
        else
        {
            read.ShouldThrow<CustodyRefusalException>().Message.ShouldBe("A roster file is larger than 1 MiB.");
        }
    }

    [Fact]
    public async Task A_name_that_no_prefix_is_shorter_than_is_not_mapped_even_when_another_prefix_exists()
    {
        // Arrange
        using var site = new CustodyStore();
        site.Write("secrets/app.sops.yaml", "p_x: plain\n");

        // Act
        var custody = await site.Prepare("version: 1\ncredentials:\n  P_*:\n    secret: secrets/app.sops.yaml#p_{name}\n");
        using var scope = custody.Enter();

        // Assert
        SiteCustody.Read("P_x").ShouldBe("plain");
        SiteCustody.Read("P_").ShouldBeNull();
        SiteCustody.Read("Q_x").ShouldBeNull();
        SiteCustody.Read("P").ShouldBeNull();
    }
}
