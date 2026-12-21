namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>recipients list</c> and <c>recipients check</c>, which start no process.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RecipientsCommandTests
{
    [Fact]
    public async Task List_prints_the_age_recipients_and_other_key_holders()
    {
        // Arrange
        using var repository = SecretsToolScenario.Unconfigured();
        repository.Write("secrets/app.sops.json", TestRecipients.Json([TestRecipients.First, TestRecipients.Second], ",\"pgp\":[{\"fp\":\"ABC\"}]"));

        // Act
        var run = await repository.Run("recipients", "list", "secrets/app.sops.json");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"age: {TestRecipients.Second}\nage: {TestRecipients.First}\nother key holder: pgp", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_passes_for_the_exact_set_in_any_order()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/app.sops.yaml", TestRecipients.Yaml([TestRecipients.Second, TestRecipients.First]));

        // Act
        var run = await repository.Run("recipients", "check", "secrets/app.sops.yaml");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("secrets/app.sops.yaml: labels consistent", StringComparison.Ordinal);
        run.Output.ShouldContain("proves labels and structure, not who can decrypt", StringComparison.Ordinal);
        run.Output.ShouldNotContain(": ok", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_reports_a_subset_a_superset_and_a_non_age_holder_with_exit_code_one()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/subset.sops.yaml", TestRecipients.Yaml([TestRecipients.First]));
        repository.Write("secrets/superset.sops.json", TestRecipients.Json([TestRecipients.First, TestRecipients.Second, TestRecipients.Third]));
        repository.Write("secrets/kms.sops.json", TestRecipients.Json([TestRecipients.First, TestRecipients.Second], ",\"hc_vault\":[{\"vault_address\":\"https://v\"}]"));

        // Act
        var subset = await repository.Run("recipients", "check", "secrets/subset.sops.yaml");
        var superset = await repository.Run("recipients", "check", "secrets/superset.sops.json");
        var kms = await repository.Run("recipients", "check", "secrets/kms.sops.json");

        // Assert
        subset.ExitCode.ShouldBe(1);
        subset.Output.ShouldContain($"secrets/subset.sops.yaml: missing recipient {TestRecipients.Second}", StringComparison.Ordinal);
        superset.ExitCode.ShouldBe(1);
        superset.Output.ShouldContain($"secrets/superset.sops.json: unexpected recipient {TestRecipients.Third}", StringComparison.Ordinal);
        kms.ExitCode.ShouldBe(1);
        kms.Output.ShouldContain("secrets/kms.sops.json: non-age key holder hc_vault", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Check_reports_a_weakened_file_and_refuses_one_that_hides_its_metadata()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("secrets/weak.sops.yaml", "password: hunter2\n" + TestRecipients.Block([TestRecipients.First, TestRecipients.Second], "    unencrypted_regex: .*\n"));
        repository.Write("secrets/hidden.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Third]) + "---\n" + TestRecipients.Block([TestRecipients.First, TestRecipients.Second]));

        // Act
        var weak = await repository.Run("recipients", "check", "secrets/weak.sops.yaml");
        var hidden = await repository.Run("recipients", "check", "secrets/hidden.sops.yaml");
        var list = await repository.Run("recipients", "list", "secrets/weak.sops.yaml");

        // Assert
        weak.ExitCode.ShouldBe(1);
        weak.Output.ShouldContain("secrets/weak.sops.yaml: weakened: non-default setting unencrypted_regex", StringComparison.Ordinal);
        hidden.ExitCode.ShouldBe(2);
        hidden.Output.ShouldBe(string.Empty);
        list.Output.ShouldContain("concern: 1 value is not encrypted", StringComparison.Ordinal);
    }


    [Fact]
    public async Task Check_fails_when_no_rule_matches_or_the_file_cannot_be_read()
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();
        repository.Write("other/app.sops.yaml", TestRecipients.Yaml([TestRecipients.First]));
        repository.Write("secrets/broken.sops.yaml", "sops: {age: []}\n");

        // Act
        var uncovered = await repository.Run("recipients", "check", "other/app.sops.yaml");
        var broken = await repository.Run("recipients", "check", "secrets/broken.sops.yaml");
        var missing = await repository.Run("recipients", "check", "secrets/missing.sops.yaml");

        // Assert
        uncovered.ShouldFail(2, "No creation rule matches this file.");
        broken.ShouldFail(2, "secrets/broken.sops.yaml:");
        missing.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task Check_uses_the_first_matching_rule()
    {
        // Arrange
        var config = "{\"version\":1,\"creationRules\":["
            + $"{{\"pathRegex\":\"^secrets/prod/\",\"recipients\":[\"{TestRecipients.First}\",\"{TestRecipients.Second}\"],\"minimumRecipients\":2}},"
            + $"{{\"pathRegex\":\"^secrets/\",\"recipients\":[\"{TestRecipients.Third}\"],\"minimumRecipients\":1}}]}}";
        using var repository = SecretsToolScenario.Configured(config);
        repository.Write("secrets/prod/a.sops.yaml", TestRecipients.Yaml([TestRecipients.First, TestRecipients.Second]));
        repository.Write("secrets/dev.sops.yaml", TestRecipients.Yaml([TestRecipients.Third]));

        // Act
        var prod = await repository.Run("recipients", "check", "secrets/prod/a.sops.yaml");
        var dev = await repository.Run("recipients", "check", "secrets/dev.sops.yaml");

        // Assert
        prod.ShouldSucceed();
        dev.ShouldSucceed();
    }

    [Theory]
    [InlineData("secrets/app.yaml")]
    [InlineData("../app.sops.yaml")]
    public async Task An_invalid_path_is_a_failure(string file)
    {
        // Arrange
        using var repository = SecretsToolScenario.WithTwoRecipients();

        // Act
        var list = await repository.Run("recipients", "list", file);
        var check = await repository.Run("recipients", "check", file);

        // Assert
        list.ExitCode.ShouldBe(2);
        check.ExitCode.ShouldBe(2);
    }
}
