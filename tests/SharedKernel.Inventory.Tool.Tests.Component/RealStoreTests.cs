using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the store against real age, sops and git with a key that the test generates, so that the formats the fakes imitate are the real ones.</summary>
public sealed class RealStoreTests
{
    private const string Skip = "age-keygen, sops and git are not all installed.";

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_credential_is_read_from_the_working_copy_and_from_the_committed_revision()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-committed\n");
        await site.Commit();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-rotated\n");
        var map = "version: 1\ncredentials:\n  FIXTURE_NOW:\n    secret: secrets/app.sops.yaml#service.token\n  FIXTURE_BEFORE:\n    secret: secrets/app.sops.yaml#service.token\n    revision: HEAD\n  FIXTURE_ABSENT:\n    secret: secrets/absent.sops.yaml#service.token\n    revision: HEAD\n    optional: true\n";
        using var scope = site.Custody(map).Enter();

        var now = SiteCustody.Read("FIXTURE_NOW");
        var before = SiteCustody.Read("FIXTURE_BEFORE");

        // Act
        var absent = SiteCustody.Read("FIXTURE_ABSENT");

        // Assert
        now.ShouldBe("fixture-rotated");
        before.ShouldBe("fixture-committed");
        absent.ShouldBeNull();
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_corrupted_file_is_refused_not_skipped_and_the_reason_holds_no_value()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        var damaged = site.Read("secrets/app.sops.yaml").Replace("    mac: ENC[AES256_GCM,data:", "    mac: ENC[AES256_GCM,data:X", StringComparison.Ordinal);
        await File.WriteAllTextAsync(Path.Join(site.Root, "secrets/app.sops.yaml"), damaged, TestContext.Current.CancellationToken);
        using var scope = site.Custody("version: 1\ncredentials:\n  FIXTURE_NOW:\n    secret: secrets/app.sops.yaml#service.token\n    optional: true\n").Enter();
        Action read = () => SiteCustody.Read("FIXTURE_NOW");

        // Act
        var refusal = read.ShouldThrow<CustodyRefusalException>();

        // Assert
        refusal.Message.ShouldBe("Credential FIXTURE_NOW: An encrypted file exists but cannot be decrypted with the supplied identity.");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_roster_in_the_real_store_expands_a_declaration()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("people.sops.yaml", RosterSite.People + "\n");
        using var scope = site.Custody("version: 1\n").Enter();
        var builder = new System.Text.StringBuilder();

        // Act
        TemplateData.Write(builder, TemplateData.From(SiteYaml.Read("names:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    where:\n      authentik_groups: family\n    as: \"{username}\"\n")));

        // Assert
        builder.ToString().ShouldBe("{\"names\": [\"alice\", \"bob\"]}");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_value_is_stored_in_the_real_file_and_the_other_keys_and_the_recipients_stay()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  keep: fixture-kept\n");
        var before = site.Read("secrets/app.sops.yaml");
        var store = site.Store();
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.minted").Value;

        await store.Store(reference, "fixture-minted \"quoted\" é", TestContext.Current.CancellationToken);

        // Act
        var after = site.Read("secrets/app.sops.yaml");

        // Assert
        after.ShouldNotBe(before);
        after.ShouldNotContain("fixture-minted", StringComparison.Ordinal);
        using var scope = site.Custody("version: 1\ncredentials:\n  FIXTURE_MINTED:\n    secret: secrets/app.sops.yaml#service.minted\n  FIXTURE_KEPT:\n    secret: secrets/app.sops.yaml#service.keep\n").Enter();
        SiteCustody.Read("FIXTURE_MINTED").ShouldBe("fixture-minted \"quoted\" é");
        SiteCustody.Read("FIXTURE_KEPT").ShouldBe("fixture-kept");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_declared_recipient_policy_is_enforced_before_any_read_or_write()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        await site.Encrypt("secrets/undeclared.sops.yaml", "service:\n  token: fixture-other\n");
        site.Declare("site.yml", ["secrets/app.sops.yaml"]);
        var policy = await SitePolicy.Load(Path.Join(site.Root, "site.yml"), TestContext.Current.CancellationToken);
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, SiteStoreTools.System) { Policy = policy };
        var declared = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;
        var undeclared = SecretRef.Create("secrets/undeclared.sops.yaml#service.token").Value;
        Func<Task> readUndeclared = async () => await store.Read(undeclared, null, TestContext.Current.CancellationToken);
        Func<Task> writeUndeclared = async () => await store.Store(undeclared, "x", TestContext.Current.CancellationToken);
        Func<Task> checkUndeclared = async () => await store.Check(undeclared, TestContext.Current.CancellationToken);

        var value = await store.Read(declared, null, TestContext.Current.CancellationToken);
        await store.Store(declared, "fixture-stored", TestContext.Current.CancellationToken);

        // Act
        var stored = await store.Read(declared, null, TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("fixture-current");
        stored.ShouldBe("fixture-stored");
        var readUndeclaredRefusal = await readUndeclared.ShouldThrow<CustodyRefusalException>();
        readUndeclaredRefusal.Message.ShouldBe("An encrypted file is not declared in the site's recipient policy.");
        var writeUndeclaredRefusal = await writeUndeclared.ShouldThrow<CustodyRefusalException>();
        writeUndeclaredRefusal.Message.ShouldBe("An encrypted file is not declared in the site's recipient policy.");
        var checkUndeclaredRefusal = await checkUndeclared.ShouldThrow<CustodyRefusalException>();
        checkUndeclaredRefusal.Message.ShouldBe("An encrypted file is not declared in the site's recipient policy.");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_file_whose_recipients_differ_from_the_declared_group_is_refused_for_every_operation_and_revision()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        await site.Commit();
        site.Declare("site.yml", ["secrets/app.sops.yaml"], other: await site.OtherRecipient());
        var policy = await SitePolicy.Load(Path.Join(site.Root, "site.yml"), TestContext.Current.CancellationToken);
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, SiteStoreTools.System) { Policy = policy };
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;
        var before = site.Read("secrets/app.sops.yaml");
        Func<Task> read = async () => await store.Read(reference, null, TestContext.Current.CancellationToken);
        Func<Task> revision = async () => await store.Read(reference, "HEAD", TestContext.Current.CancellationToken);
        Func<Task> write = async () => await store.Store(reference, "x", TestContext.Current.CancellationToken);

        // Act, Assert
        var readRefusal = await read.ShouldThrow<CustodyRefusalException>();
        readRefusal.Message.ShouldBe("An encrypted file does not match the site's declared recipient policy.");
        var revisionRefusal = await revision.ShouldThrow<CustodyRefusalException>();
        revisionRefusal.Message.ShouldBe("An encrypted file does not match the site's declared recipient policy.");
        var writeRefusal = await write.ShouldThrow<CustodyRefusalException>();
        writeRefusal.Message.ShouldBe("An encrypted file does not match the site's declared recipient policy.");
        site.Read("secrets/app.sops.yaml").ShouldBe(before);
    }

    [Fact]
    public async Task An_unreadable_or_invalid_site_declaration_is_refused_when_the_policy_is_loaded()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Join(directory.Path, "bad.yml"), "schemaVersion: 7\n", TestContext.Current.CancellationToken);

        // Act
        Func<Task> load = async () => await SitePolicy.Load(Path.Join(directory.Path, "bad.yml"), TestContext.Current.CancellationToken);

        // Assert
        var loadRefusal = await load.ShouldThrow<CustodyRefusalException>();
        loadRefusal.Message.ShouldBe("The site declaration named by the credentials document cannot be read or is invalid.");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_declared_file_that_is_not_a_sops_file_is_refused_as_unreadable_metadata()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        Directory.CreateDirectory(Path.Join(site.Root, "secrets"));
        await File.WriteAllTextAsync(Path.Join(site.Root, "secrets/app.sops.yaml"), "service:\n  token: not-encrypted\n", TestContext.Current.CancellationToken);
        site.Declare("site.yml", ["secrets/app.sops.yaml"]);
        var policy = await SitePolicy.Load(Path.Join(site.Root, "site.yml"), TestContext.Current.CancellationToken);
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, SiteStoreTools.System) { Policy = policy };

        // Act
        Func<Task> read = async () => await store.Read(SecretRef.Create("secrets/app.sops.yaml#service.token").Value, null, TestContext.Current.CancellationToken);

        // Assert
        var readRefusal = await read.ShouldThrow<CustodyRefusalException>();
        readRefusal.Message.ShouldBe("The recipient metadata of an encrypted file cannot be read.");
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_new_version_that_is_encrypted_to_other_recipients_is_refused_before_it_replaces_the_file()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-current\n");
        site.Declare("site.yml", ["secrets/app.sops.yaml"]);
        var other = await site.OtherRecipient();
        await site.Encrypt("secrets/other.sops.yaml", "service:\n  token: fixture-other\n", other);
        var before = site.Read("secrets/app.sops.yaml");
        using var custody = new CustodyStore();
        custody.Sops.SetResult = site.Read("secrets/other.sops.yaml");
        var policy = await SitePolicy.Load(Path.Join(site.Root, "site.yml"), TestContext.Current.CancellationToken);
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, new SiteStoreTools(() => custody.Sops, () => null, custody.Git)) { Policy = policy };
        Func<Task> keep = async () => await store.Store(SecretRef.Create("secrets/app.sops.yaml#service.token").Value, "fixture-new", TestContext.Current.CancellationToken);

        // Act
        var refusal = await keep.ShouldThrow<CustodyRefusalException>();

        // Assert
        refusal.Message.ShouldBe("An encrypted file does not match the site's declared recipient policy.");
        site.Read("secrets/app.sops.yaml").ShouldBe(before);
    }

    [Fact(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.Available), Skip = Skip)]
    public async Task A_store_into_a_file_that_violates_the_policy_never_reaches_sops()
    {
        // Arrange
        using var site = new RealSite();
        await site.Start();
        var other = await site.OtherRecipient();
        await site.Encrypt("secrets/app.sops.yaml", "service:\n  token: fixture-current\n", other);
        site.Declare("site.yml", ["secrets/app.sops.yaml"]);
        using var custody = new CustodyStore();
        var policy = await SitePolicy.Load(Path.Join(site.Root, "site.yml"), TestContext.Current.CancellationToken);
        var store = new SiteStore(site.Root, AgeIdentityRef.Create(site.Identity).Value, new SiteStoreTools(() => custody.Sops, () => null, custody.Git)) { Policy = policy };
        var reference = SecretRef.Create("secrets/app.sops.yaml#service.token").Value;

        // Act
        Func<Task> keep = async () => await store.StoreMany([(reference, [1, 2, 3])], TestContext.Current.CancellationToken);

        // Assert
        var keepRefusal = await keep.ShouldThrow<CustodyRefusalException>();
        keepRefusal.Message.ShouldBe("An encrypted file does not match the site's declared recipient policy.");
        custody.Sops.Set.ShouldBeEmpty();
    }
}
