using System.Text.Json.Nodes;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the remaining boundaries and fallbacks: declaration limits and messages, hostile list entries, defaults, and the encrypted-store refusals.</summary>
public sealed class VaultwardenEdgeTests
{
    [Theory]
    [InlineData("username: svc", "username: \"{0}\"", 256, true)]
    [InlineData("username: svc", "username: \"{0}\"", 257, false)]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"https://beta.example.test/{0}\"", 2022, true)]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"https://beta.example.test/{0}\"", 2023, false)]
    [InlineData("username: svc", "username: svc, notes: \"{0}\"", 10_000, true)]
    [InlineData("username: svc", "username: svc, notes: \"{0}\"", 10_001, false)]
    [InlineData("field: token", "field: \"{0}\"", 128, true)]
    [InlineData("field: token", "field: \"{0}\"", 129, false)]
    [InlineData("version: 1", "deviceId: \"{0}\"\nversion: 1", 64, true)]
    [InlineData("version: 1", "deviceId: \"{0}\"\nversion: 1", 65, false)]
    public async Task A_value_at_its_length_limit_is_accepted_and_one_beyond_it_is_refused_with_the_name_of_the_value(string find, string template, int length, bool accepted)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", VaultwardenSites.With(find, string.Format(System.Globalization.CultureInfo.InvariantCulture, template, new string('a', length))));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(accepted ? 0 : 2, result.Output);
        if (!accepted)
        {
            f.Transports.ShouldBe(0);
            result.Output.ShouldMatch(@"^Invalid vault declaration: (username|uri|notes|field) is too long\.\n$|^Invalid vault declaration: deviceId may hold only letters, digits, hyphen, underscore and dot\.\n$");
        }
    }

    [Theory]
    [InlineData("http://localhost:8443", true)]
    [InlineData("http://127.0.0.1", true)]
    [InlineData("http://[::1]:80", true)]
    [InlineData("http://vault.example.test", false)]
    [InlineData("ftp://vault.example.test", false)]
    [InlineData("not a uri", false)]
    [InlineData("vault.example.test", false)]
    [InlineData("https://", false)]
    [InlineData("https://vault.example.test#frag", false)]
    public async Task An_endpoint_is_accepted_only_as_a_credential_free_origin(string endpoint, bool accepted)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", VaultwardenSites.With("endpoint: https://vault.example.test", "endpoint: \"" + endpoint + "\""));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        if (accepted)
        {
            result.ExitCode.ShouldBe(0, result.Output);
            return;
        }

        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe("Invalid vault declaration: endpoint must be an https origin, or http only for a loopback address, without credentials, path, query or fragment.\n");
    }

    [Fact]
    public async Task A_declaration_of_exactly_two_hundred_fifty_six_kibibytes_is_accepted()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var padded = VaultwardenSites.Padded(262_144);

        // Assert
        System.Text.Encoding.UTF8.GetByteCount(padded).ShouldBe(262_144);
        var result = await f.Run("plan", padded);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_declaration_of_more_than_two_hundred_fifty_six_kibibytes_is_refused_with_its_reason()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", VaultwardenSites.Padded(262_145));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldBe("Invalid vault declaration: The declaration is larger than 256 KiB.\n");
    }

    [Theory]
    [InlineData("iterations: 2, memoryMiB: 16, parallelism: 1", "memoryMiB: 16, parallelism: 1", "kdf.iterations is required for argon2id.")]
    [InlineData("iterations: 2, memoryMiB: 16, parallelism: 1", "iterations: 2, parallelism: 1", "kdf.memoryMiB is required for argon2id.")]
    [InlineData("iterations: 2, memoryMiB: 16, parallelism: 1", "iterations: 2, memoryMiB: 16", "kdf.parallelism is required for argon2id.")]
    [InlineData("version: 1", "version: 2", "Only version 1 is supported.")]
    public async Task A_refused_declaration_prints_the_reason_after_a_fixed_prefix(string find, string replace, string reason)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var planRun = await f.Run("plan", VaultwardenSites.With(find, replace));
        planRun.ShouldPrintExactly(2, "Invalid vault declaration: " + reason + "\n");
    }

    [Fact]
    public async Task A_declaration_that_is_not_text_is_refused_with_the_reason_and_a_missing_one_without()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var path = Path.Join(f.Directory, "bytes.yml");
        await File.WriteAllBytesAsync(path, [0xFF, 0xFE, 0xFD, 0x80], TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var io = new System.CommandLine.InvocationConfiguration { Output = output, Error = error };

        // Act
        var r2 = await new VaultwardenOperator().Run(io, "plan", new VaultwardenRequest(path, null, null, null), TestContext.Current.CancellationToken);

        // Assert
        r2.ShouldBe(2);
        var r3 = await new VaultwardenOperator().Run(io, "plan", new VaultwardenRequest(Path.Join(f.Directory, "absent.yml"), null, null, null), TestContext.Current.CancellationToken);
        r3.ShouldBe(2);
        error.ToString().ShouldBe("Invalid vault declaration: The declaration is not valid UTF-8.\nInvalid vault declaration.\n");
    }

    [Fact]
    public async Task The_encrypted_store_is_read_relative_to_the_given_root_or_else_to_the_declaration_directory()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var roots = new List<string>();
        var path = Path.Join(f.Directory, "private-vault.yml");
        await File.WriteAllTextAsync(path, VaultwardenFixture.Declaration, TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var io = new System.CommandLine.InvocationConfiguration { Output = output, Error = error };
        var worker = new VaultwardenOperator(null, static _ => "master", (root, _, _, _) =>
        {
            roots.Add(root);
            return Task.FromResult(Results.Result.Error<SecretBytes>("missing"));
        });

        // Act
        var r4 = await worker.Run(io, "plan", new VaultwardenRequest(path, "/explicit/root", null, null), TestContext.Current.CancellationToken);

        // Assert
        r4.ShouldBe(2);
        var r5 = await worker.Run(io, "plan", new VaultwardenRequest(path, null, null, null), TestContext.Current.CancellationToken);
        r5.ShouldBe(2);
        roots.ShouldBe(["/explicit/root", f.Directory]);
        error.ToString().ShouldBe("The value of item 'alpha token' could not be read from the encrypted store, is empty or is not UTF-8 text; nothing was sent.\nThe value of item 'alpha token' could not be read from the encrypted store, is empty or is not UTF-8 text; nothing was sent.\n");
    }

    [Fact]
    public async Task An_unusable_recipient_check_and_an_unreadable_password_each_stop_with_their_own_line()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var recipients = await f.Run("apply", inventory: Path.Join(f.Directory, "absent.yaml"));

        // Assert
        recipients.ShouldNotLeakSecrets();
        recipients.ShouldNotHaveWrittenUnlessApplying();
        recipients.ShouldBe((2, "The encrypted store failed its recipient check; nothing was sent.\n"));
        f.Variables.Clear();
        var applyRun = await f.Run("apply");
        applyRun.ShouldPrintExactly(2, "The environment variable MASTER_REF is not set; nothing was sent.\n");
    }

    [Fact]
    public async Task The_store_refuses_a_missing_or_unusable_identity_with_a_line_that_says_what_to_supply()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var reference = SecretRef.Create("app.sops.yaml#vault.alpha").Value;

        // Act
        var none = await VaultwardenStore.Read(f.Directory, reference, null, TestContext.Current.CancellationToken);

        // Assert
        none.TryGetError(out var first).ShouldBeTrue();
        first!.Detail.ShouldBe("Supply an age identity file.");
        var missing = await VaultwardenStore.Read(f.Directory, reference, "", TestContext.Current.CancellationToken);
        missing.TryGetError(out var second).ShouldBeTrue();
        second!.Detail.ShouldBe("Supply a usable age identity file and the SOPS executable.");
    }

    [Fact]
    public async Task A_note_without_a_declared_field_keeps_its_value_in_a_field_named_token_and_a_declared_name_is_used()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var r6 = await f.Run("apply", VaultwardenSites.With("kind: note, secret: \"app.sops.yaml#vault.alpha\", field: token", "kind: note, secret: \"app.sops.yaml#vault.alpha\""));

        // Assert
        r6.ShouldNotLeakSecrets();
        r6.ShouldNotHaveWrittenUnlessApplying();
        r6.ExitCode.ShouldBe(0);
        using var key = f.OrganizationKey();
        var note = f.Server.Ciphers.First(static cipher => cipher["type"]!.GetValue<int>() == 2);
        VaultwardenFixture.Text(note["fields"]![0]!["name"], key).ShouldBe("token");
        using var named = new VaultwardenFixture();
        var r7 = await named.Run("apply", VaultwardenSites.With("field: token", "field: api-key"));
        r7.ShouldNotLeakSecrets();
        r7.ShouldNotHaveWrittenUnlessApplying();
        r7.ExitCode.ShouldBe(0);
        using var namedKey = named.OrganizationKey();
        VaultwardenFixture.Text(named.Server.Ciphers.First(static cipher => cipher["type"]!.GetValue<int>() == 2)["fields"]![0]!["name"], namedKey).ShouldBe("api-key");
    }

    [Fact]
    public async Task A_profile_without_organizations_is_an_account_that_belongs_to_none()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var r8 = await f.Run("apply");

        // Assert
        r8.ShouldNotLeakSecrets();
        r8.ShouldNotHaveWrittenUnlessApplying();
        r8.ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (path == "api/sync")
            {
                body!["profile"]!.AsObject().Remove("organizations");
            }

            return body;
        };
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(0, "PENDING organization 'Home': create\n");
    }

    [Fact]
    public async Task A_server_that_creates_nothing_is_reported_for_the_organization_and_for_the_collection()
    {
        // Arrange
        using var f = new VaultwardenFixture { Rewrite = static (path, body) => path == "api/organizations" ? new JsonObject() : body };
        var applyRun = await f.Run("apply");
        applyRun.ShouldPrintExactly(2, "CONVERGED account registered\nThe server did not confirm the declared state: The server created no organization.\n");
        using var g = new VaultwardenFixture();

        // Act
        var r9 = await g.Run("apply");

        // Assert
        r9.ShouldNotLeakSecrets();
        r9.ShouldNotHaveWrittenUnlessApplying();
        r9.ExitCode.ShouldBe(0);
        g.Rewrite = (path, body) => path.EndsWith("/collections", StringComparison.Ordinal) && body is JsonObject { } obj && !obj.ContainsKey("data") ? new JsonObject() : body;
        var secondApplyRun = await g.Run("apply", VaultwardenSites.With("collection: Shared", "collection: Other"));
        secondApplyRun.ShouldPrintExactly(2, "OK organization 'Home'\nThe server did not confirm the declared state: The server created no collection.\n");
    }

    [Fact]
    public async Task Collections_that_the_key_cannot_name_never_match_and_do_not_stop_the_run()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var r10 = await f.Run("apply");

        // Assert
        r10.ShouldNotLeakSecrets();
        r10.ShouldNotHaveWrittenUnlessApplying();
        r10.ExitCode.ShouldBe(0);
        f.Server.AddCollection("2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=");
        f.Rewrite = (path, body) =>
        {
            if (path.EndsWith("/collections", StringComparison.Ordinal) && body?["data"] is JsonArray data)
            {
                data.Add(new JsonObject { ["id"] = "no-name" });
                data.Add(new JsonObject { ["id"] = "number-name", ["name"] = 5 });
            }

            return body;
        };
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(0, "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nOK item 'beta login'\n");
    }

    [Fact]
    public async Task Two_collections_with_the_declared_name_are_refused_with_their_count()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var r11 = await f.Run("apply");

        // Assert
        r11.ShouldNotLeakSecrets();
        r11.ShouldNotHaveWrittenUnlessApplying();
        r11.ExitCode.ShouldBe(0);
        using var key = f.OrganizationKey();
        f.Server.AddCollection(Cryptography.BitwardenEncString.EncryptText("Shared", key));
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(2, "OK organization 'Home'\nThe server did not confirm the declared state: 2 collections share the declared name; delete the extras in the web vault, then run again.\n");
    }

    [Fact]
    public async Task Only_live_items_of_the_declared_collection_count_and_an_item_in_several_collections_counts_once()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var r12 = await f.Run("apply");

        // Assert
        r12.ShouldNotLeakSecrets();
        r12.ShouldNotHaveWrittenUnlessApplying();
        r12.ExitCode.ShouldBe(0);
        var trashed = f.Seed("trashed", 2);
        trashed["deletedDate"] = "2030-01-01T00:00:00Z";
        var elsewhere = f.Seed("elsewhere", 2);
        elsewhere["collectionIds"] = new JsonArray("other");
        var loose = f.Seed("loose", 2);
        loose.Remove("collectionIds");
        var shared = f.Seed("shared", 2);
        shared["collectionIds"] = new JsonArray("other", f.Server.CollectionId);
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(0, "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nOK item 'beta login'\nNOTE undeclared item 'shared' is in the collection and left alone\n");
    }

    [Fact]
    public async Task An_unreadable_item_in_the_collection_is_left_out_of_the_plan()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var r13 = await f.Run("apply");

        // Assert
        r13.ShouldNotLeakSecrets();
        r13.ShouldNotHaveWrittenUnlessApplying();
        r13.ExitCode.ShouldBe(0);
        var broken = f.Seed("broken", 2);
        broken["name"] = "2.AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAA==|AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
        var planRun = await f.Run("plan");
        planRun.ShouldPrintExactly(0, "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nOK item 'beta login'\n");
    }

    [Fact]
    public async Task Only_a_note_item_carries_a_hidden_field_name()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "declaration.yml");
        await File.WriteAllTextAsync(path, VaultwardenFixture.Declaration, TestContext.Current.CancellationToken);

        // Act
        var site = await VaultwardenSiteReader.Read(path, TestContext.Current.CancellationToken);

        // Assert
        site.Items.Select(static item => (item.Name, item.Kind, item.Field)).ShouldBe([("alpha token", VaultwardenItemKind.Note, "token"), ("beta login", VaultwardenItemKind.Login, null)]);
    }

    /// <summary>Indicates that the SOPS executable is on PATH.</summary>
    public static bool SopsInstalled => Processes.PathExecutableResolver.Default.Find("sops") is not null;

    [Fact(SkipUnless = nameof(SopsInstalled), Skip = "The SOPS executable is not on PATH.")]
    public async Task A_usable_identity_path_reaches_the_decryption_when_the_executable_is_present()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        var read = await VaultwardenStore.Read(directory.Path, SecretRef.Create("app.sops.yaml#vault.alpha").Value, Path.Join(directory.Path, "absent.age"), TestContext.Current.CancellationToken);

        // Assert
        read.TryGetError(out var error).ShouldBeTrue();
        error!.Detail.ShouldNotBe("Supply a usable age identity file and the SOPS executable.");
    }
}
