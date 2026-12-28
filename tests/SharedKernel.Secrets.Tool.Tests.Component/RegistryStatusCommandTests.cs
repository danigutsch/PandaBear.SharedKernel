namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>registry status</c>, which judges every declared credential from names and dates and reads no value.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RegistryStatusCommandTests
{
    private const string RegistryPath = ".config/sharedkernel-secrets-registry.json";

    [Fact]
    public async Task A_declared_key_that_the_file_stores_is_present()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("secrets/app.sops.yaml#db: present", StringComparison.Ordinal);
        run.Output.ShouldContain("1 credentials declared: 1 present, 0 missing, 0 overdue, 0 due within 0 days, 0 without a usable date. 0 stored keys are not declared, 0 files cannot be read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_key_of_a_JSON_document_is_present()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/app.sops.json", TestRecipients.Json([TestRecipients.First, TestRecipients.Second]));
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.json"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("secrets/app.sops.json#db: present", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_that_the_file_does_not_store_and_a_file_that_does_not_exist_are_missing()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials(
            """{"key":"db","file":"secrets/app.sops.yaml"}""",
            """{"key":"forge_token","file":"secrets/app.sops.yaml"}""",
            """{"key":"db","file":"secrets/absent.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ExitCode.ShouldBe(1, "a missing credential needs action");
        run.Output.ShouldContain("secrets/app.sops.yaml#forge_token: missing, the file has no such key", StringComparison.Ordinal);
        run.Output.ShouldContain("secrets/absent.sops.yaml#db: missing, the file does not exist", StringComparison.Ordinal);
        run.Output.ShouldContain("3 credentials declared: 1 present, 2 missing,", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credential_older_than_its_maximum_age_is_overdue()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.yaml","maxAgeDays":90,"lastChanged":"2000-01-01"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ExitCode.ShouldBe(1, "an overdue credential needs action");
        run.Output.ShouldContain("secrets/app.sops.yaml#db: overdue, changed 2000-01-01, ", StringComparison.Ordinal);
        run.Output.ShouldContain(" days ago, maximum 90", StringComparison.Ordinal);
        run.Output.ShouldContain("1 credentials declared: 0 present, 0 missing, 1 overdue,", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credential_that_falls_due_within_the_asked_days_is_due_and_is_present_without_the_option()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.yaml","maxAgeDays":200000,"lastChanged":"2000-01-01"}""");

        // Act
        var run = await repository.Run("registry", "status", "--due-within", "200000");

        // Assert
        run.ExitCode.ShouldBe(1, "a credential that falls due within the asked days needs action");
        run.Output.ShouldContain("secrets/app.sops.yaml#db: due in ", StringComparison.Ordinal);
        run.Output.ShouldContain("1 due within 200000 days", StringComparison.Ordinal);
        var withoutOption = await repository.Run("registry", "status");
        withoutOption.ShouldSucceed();
        withoutOption.Output.ShouldContain("secrets/app.sops.yaml#db: present, changed 2000-01-01, ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"key":"db","file":"secrets/app.sops.yaml","maxAgeDays":90}""", "no date, a maximum age of 90 days needs lastChanged")]
    [InlineData("""{"key":"db","file":"secrets/app.sops.yaml","maxAgeDays":90,"lastChanged":"9999-01-01"}""", "the date 9999-01-01 is in the future")]
    public async Task A_maximum_age_without_a_date_in_the_past_needs_action(string entry, string expected)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials(entry);

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ExitCode.ShouldBe(1, "an age that cannot be judged needs action");
        run.Output.ShouldContain($"secrets/app.sops.yaml#db: {expected}", StringComparison.Ordinal);
        run.Output.ShouldContain("1 without a usable date", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stored_key_that_no_entry_declares_is_reported_and_needs_action()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/app.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second], dataLines: $"left_over: {TestRecipients.Encrypted}\n"));
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ExitCode.ShouldBe(1, "a stored key that nothing declares needs action");
        run.Output.ShouldContain("secrets/app.sops.yaml#left_over: stored but not declared", StringComparison.Ordinal);
        run.Output.ShouldContain("1 stored keys are not declared", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_not_an_encrypted_document_cannot_be_judged_and_outranks_what_needs_action()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.Write("secrets/plain.sops.yaml", "db: 1\n");
        repository.DeclareCredentials(
            """{"key":"db","file":"secrets/plain.sops.yaml"}""",
            """{"key":"forge_token","file":"secrets/app.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldFail(2, "secrets/plain.sops.yaml: unreadable, ");
        run.Output.ShouldContain("secrets/app.sops.yaml#forge_token: missing, the file has no such key", StringComparison.Ordinal);
        run.Output.ShouldContain("1 files cannot be read", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not JSON")]
    [InlineData("[]")]
    [InlineData("""{"db":"x"}""")]
    [InlineData("""{"db":"x","sops":"text"}""")]
    public async Task A_JSON_file_without_an_object_of_metadata_cannot_be_judged(string document)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.Write("secrets/plain.sops.json", document);
        repository.DeclareCredentials("""{"key":"db","file":"secrets/plain.sops.json"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldFail(2, "secrets/plain.sops.json: unreadable, The file is not a SOPS document with one 'sops' block.");
    }

    [Fact]
    public async Task A_directory_and_an_empty_file_in_the_place_of_a_declared_file_cannot_be_judged()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.Write("secrets/folder.sops.yaml/inside.txt", "x");
        repository.Write("secrets/empty.sops.yaml", string.Empty);
        repository.DeclareCredentials(
            """{"key":"db","file":"secrets/folder.sops.yaml"}""",
            """{"key":"db","file":"secrets/empty.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldFail(2, "secrets/folder.sops.yaml: unreadable, The path names a directory.");
        run.Error.ShouldContain("secrets/empty.sops.yaml: unreadable, ", StringComparison.Ordinal);
        run.Output.ShouldContain("2 files cannot be read", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_file_behind_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        File.CreateSymbolicLink(repository.PathOf("secrets/link.sops.yaml"), repository.PathOf(SecretsToolScenario.SecretFile));
        repository.DeclareCredentials("""{"key":"db","file":"secrets/link.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldFail(2, "secrets/link.sops.yaml: unreadable, A symbolic link is not followed in a file path.");
    }

    [Fact]
    public async Task A_recorded_date_without_a_maximum_age_is_reported_and_never_falls_due()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.yaml","lastChanged":"2000-01-01"}""");

        // Act
        var run = await repository.Run("registry", "status", "--due-within", "30");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("secrets/app.sops.yaml#db: present, changed 2000-01-01, ", StringComparison.Ordinal);
        run.Output.ShouldNotContain("maximum", StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_output_repeats_a_stored_value()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials(
            """{"key":"db","file":"secrets/app.sops.yaml","maxAgeDays":90,"lastChanged":"2000-01-01"}""",
            """{"key":"forge_token","file":"secrets/app.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.Output.ShouldNotContain("ENC[", StringComparison.Ordinal);
        run.Error.ShouldNotContain("ENC[", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repository_without_a_registry_file_has_no_result()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldFail(2, ".config/sharedkernel-secrets-registry.json does not exist.");
    }

    [Theory]
    [InlineData("""{"version":2,"credentials":[]}""", "$.version must be 1.")]
    [InlineData("""{"version":1,"credentials":[]}""", "declares no credential, so nothing was checked.")]
    [InlineData("""{"version":1,"credentials":[{"key":"db","file":"secrets/app.sops.yaml","owner":"me"}]}""", ".config/sharedkernel-secrets-registry.json")]
    [InlineData("""{"version":1,"credentials":[null]}""", "$.credentials[0] must be an object with key and file.")]
    [InlineData("""{"version":1,"credentials":[{"key":"","file":"secrets/app.sops.yaml"}]}""", "$.credentials[0].key must be 1 to 128 letters, digits, '_' or '-'.")]
    [InlineData("""{"version":1,"credentials":[{"key":"d b","file":"secrets/app.sops.yaml"}]}""", "$.credentials[0].key must be 1 to 128 letters, digits, '_' or '-'.")]
    [InlineData("""{"version":1,"credentials":[{"key":"db","file":"secrets/app.yaml"}]}""", "$.credentials[0].file: File name must match '*.sops.*'.")]
    [InlineData("""{"version":1,"credentials":[{"key":"db","file":"secrets/app.sops.env"}]}""", "$.credentials[0].file must be a YAML or JSON file.")]
    [InlineData("""{"version":1,"credentials":[{"key":"db","file":"secrets/app.sops.yaml","maxAgeDays":0}]}""", "$.credentials[0].maxAgeDays must be at least 1.")]
    [InlineData("""{"version":1,"credentials":[{"key":"db","file":"secrets/app.sops.yaml","lastChanged":"27.12.2026"}]}""", "$.credentials[0].lastChanged must be a date written as yyyy-MM-dd.")]
    [InlineData("""{"version":1,"credentials":[{"key":"db","file":"secrets/app.sops.yaml"},{"key":"db","file":"secrets/app.sops.yaml"}]}""", "$.credentials[1] declares the key of $.credentials[0] again.")]
    public async Task An_invalid_registry_file_has_no_result_and_names_the_problem(string registry, string expected)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.Write(RegistryPath, registry);

        // Act
        var run = await repository.Run("registry", "status");

        // Assert
        run.ShouldFail(2, expected);
    }

    [Fact]
    public async Task A_negative_number_of_days_is_refused()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithEncryptedSecret();
        repository.DeclareCredentials("""{"key":"db","file":"secrets/app.sops.yaml"}""");

        // Act
        var run = await repository.Run("registry", "status", "--due-within", "-1");

        // Assert
        run.ShouldFail(2, "--due-within must be 0 or more days.");
    }
}
