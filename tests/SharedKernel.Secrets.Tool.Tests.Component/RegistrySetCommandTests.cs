using System.Text;
using System.Text.Json;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>registry set</c> with a fake sops: a declared key gets a value from standard input, and the registry records the day it changed.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RegistrySetCommandTests
{
    private const string Name = RegistrySetScenario.File + "#" + RegistrySetScenario.Key;

    [Fact]
    public async Task A_new_value_replaces_the_stored_one_and_the_registry_records_today()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        var today = RegistrySetScenario.Today;

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue + "\n");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe($"{Name}: stored, changed {today}.\n");
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Updated);
        scenario.SopsCommands.ShouldBe(["decrypt", "version", "set"]);
        var registry = await scenario.ReadRegistry();
        using var document = JsonDocument.Parse(registry);
        var entry = document.RootElement.GetProperty("credentials")[0];
        entry.GetProperty("lastChanged").GetString().ShouldBe(today);
        entry.GetProperty("maxAgeDays").GetInt32().ShouldBe(90);
        entry.GetProperty("key").GetString().ShouldBe(RegistrySetScenario.Key);
        entry.GetProperty("file").GetString().ShouldBe(RegistrySetScenario.File);
    }

    [Fact]
    public async Task The_value_reaches_sops_on_standard_input_only_and_no_output_repeats_it()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue + "\n");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldNotContain(RegistrySetScenario.NewValue, StringComparison.Ordinal);
        run.Error.ShouldNotContain(RegistrySetScenario.NewValue, StringComparison.Ordinal);
        string[] exposed = [.. scenario.SopsArguments.Where(static argument => argument.Contains(RegistrySetScenario.NewValue, StringComparison.Ordinal))];
        exposed.ShouldBeEmpty();
        Encoding.UTF8.GetString(scenario.Sops.Inputs[^1]).ShouldBe(JsonSerializer.Serialize(RegistrySetScenario.NewValue));
        var registry = await scenario.ReadRegistry();
        registry.ShouldNotContain(RegistrySetScenario.NewValue, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_that_the_file_already_stores_changes_neither_the_file_nor_the_date()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.StoredValue = RegistrySetScenario.NewValue;

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue + "\n");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe($"{Name}: unchanged, the file already stores this value. The recorded date stays as it is.\n");
        scenario.SopsCommands.ShouldBe(["decrypt"]);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Original);
        var registry = await scenario.ReadRegistry();
        registry.ShouldBe(scenario.OriginalRegistry);
    }

    [Fact]
    public async Task A_declared_key_that_the_file_does_not_hold_yet_is_added_without_decrypting()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithoutStoredKey();

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldSucceed();
        scenario.SopsCommands.ShouldBe(["version", "set"]);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Updated);
        run.Output.ShouldBe($"{Name}: stored, changed {RegistrySetScenario.Today}.\n");
    }

    [Fact]
    public async Task A_key_that_the_registry_does_not_declare_is_refused_before_sops_starts()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        RecordedInput input = new(RegistrySetScenario.NewValue);
        var run = await scenario.SetKey("other_token", input);

        // Assert
        run.ShouldFail(2, ".config/sharedkernel-secrets-registry.json declares no key other_token. Nothing was read or written.");
        input.IsOpened.ShouldBeFalse();
        scenario.Sops.Requests.ShouldBeEmpty();
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Original);
    }

    [Fact]
    public async Task A_key_that_two_files_declare_needs_the_file_to_be_named()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.Declare(
            $$"""{"key":"{{RegistrySetScenario.Key}}","file":"secrets/other.sops.yaml"}""",
            $$"""{"key":"{{RegistrySetScenario.Key}}","file":"{{RegistrySetScenario.File}}"}""");

        // Act
        var refused = await scenario.Set(RegistrySetScenario.NewValue);
        var named = await scenario.Set(RegistrySetScenario.NewValue, "--file", RegistrySetScenario.File);

        // Assert
        refused.ShouldFail(2, $"declares the key {RegistrySetScenario.Key} for secrets/other.sops.yaml and {RegistrySetScenario.File}. Name one with --file.");
        named.ShouldSucceed();
        var registry = await scenario.ReadRegistry();
        using var document = JsonDocument.Parse(registry);
        var credentials = document.RootElement.GetProperty("credentials");
        credentials[0].TryGetProperty("lastChanged", out _).ShouldBeFalse();
        credentials[1].GetProperty("lastChanged").GetString().ShouldBe(RegistrySetScenario.Today);
    }

    [Fact]
    public async Task A_file_that_the_registry_does_not_declare_for_the_key_is_refused()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue, "--file", "secrets/other.sops.yaml");

        // Assert
        run.ShouldFail(2, $"declares no key {RegistrySetScenario.Key} for secrets/other.sops.yaml. Nothing was read or written.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("with a null\0character")]
    public async Task A_value_that_is_not_text_of_at_least_one_byte_is_refused_before_sops_starts(string value)
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.Set(value);

        // Assert
        run.ShouldFail(2, "The value from standard input must be text of 1 byte to 64 KiB without null characters.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_terminal_as_standard_input_is_refused_before_anything_is_read()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.SetFromTerminal();

        // Assert
        run.ShouldFail(2, "registry set reads the value from a pipe, and standard input is a terminal. Nothing was read or written.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Without_an_identity_nothing_is_read_or_written()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.Run(RegistrySetScenario.NewValue, "registry", "set", RegistrySetScenario.Key);

        // Assert
        run.ShouldFail(2, "No identity file: pass --identity <path> or set SOPS_AGE_KEY_FILE to the path of an identity file.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_of_sops_leaves_the_file_and_the_date_as_they_were()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.SetFails = true;

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, "Nothing was written.");
        run.Error.ShouldNotContain(RegistrySetScenario.NewValue, StringComparison.Ordinal);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Original);
        var registry = await scenario.ReadRegistry();
        registry.ShouldBe(scenario.OriginalRegistry);
    }

    [Fact]
    public async Task A_sops_that_cannot_read_a_value_from_standard_input_is_refused()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.SopsVersion = "sops 3.10.2";

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, "Setting a value needs sops 3.11.0 or newer");
        scenario.SopsCommands.ShouldBe(["decrypt", "version"]);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Original);
    }

    [Fact]
    public async Task A_declared_file_that_does_not_exist_is_refused_and_the_date_stays()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.Declare($$"""{"key":"{{RegistrySetScenario.Key}}","file":"secrets/absent.sops.yaml","lastChanged":"{{RegistrySetScenario.RecordedDate}}"}""");
        var declared = await scenario.ReadRegistry();

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, "secrets/absent.sops.yaml");
        scenario.Sops.Requests.ShouldBeEmpty();
        var registry = await scenario.ReadRegistry();
        registry.ShouldBe(declared);
    }

    [UnixFact]
    public async Task A_registry_that_cannot_be_written_is_reported_with_the_date_to_record_after_the_value_is_stored()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.SetWithReadOnlyRegistryDirectory(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, $"{Name}: stored, but .config/sharedkernel-secrets-registry.json could not be written");
        run.Error.ShouldContain($"Set lastChanged of the entry to {RegistrySetScenario.Today}.", StringComparison.Ordinal);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Updated);
        var registry = await scenario.ReadRegistry();
        registry.ShouldBe(scenario.OriginalRegistry);
    }

    [Fact]
    public async Task An_entry_that_moved_in_the_registry_while_the_value_was_stored_still_gets_the_date()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.WhileSopsSets = () => scenario.Declare(
            """{"key":"added_meanwhile","file":"secrets/other.sops.yaml"}""",
            $$"""{"key":"{{RegistrySetScenario.Key}}","file":"{{RegistrySetScenario.File}}","maxAgeDays":90,"lastChanged":"{{RegistrySetScenario.RecordedDate}}"}""");

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldSucceed();
        var registry = await scenario.ReadRegistry();
        using var document = JsonDocument.Parse(registry);
        var credentials = document.RootElement.GetProperty("credentials");
        credentials[0].TryGetProperty("lastChanged", out _).ShouldBeFalse();
        credentials[1].GetProperty("key").GetString().ShouldBe(RegistrySetScenario.Key);
        credentials[1].GetProperty("lastChanged").GetString().ShouldBe(RegistrySetScenario.Today);
    }

    [Fact]
    public async Task A_registry_that_no_longer_declares_the_key_after_the_value_was_stored_is_reported_with_the_date()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.WhileSopsSets = () => scenario.Declare("""{"key":"added_meanwhile","file":"secrets/other.sops.yaml"}""");

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, $"{Name}: stored, but .config/sharedkernel-secrets-registry.json could not be written");
        run.Error.ShouldContain($"it no longer declares the key {RegistrySetScenario.Key} for {RegistrySetScenario.File}.", StringComparison.Ordinal);
        run.Error.ShouldContain($"Set lastChanged of the entry to {RegistrySetScenario.Today}.", StringComparison.Ordinal);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Updated);
    }

    [Fact]
    public async Task A_registry_that_was_deleted_after_the_value_was_stored_is_reported_with_the_date()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.WhileSopsSets = scenario.DeleteRegistry;

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, $"{Name}: stored, but .config/sharedkernel-secrets-registry.json could not be written");
        run.Error.ShouldContain($"Set lastChanged of the entry to {RegistrySetScenario.Today}.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_that_holds_a_map_is_refused_because_one_value_would_replace_all_of_it()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithMapUnderKey();

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, $"{Name} holds a list or a map, and one value would replace all of it.");
        scenario.Sops.Requests.ShouldBeEmpty();
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Original);
    }

    [UnixFact]
    public async Task The_registry_file_keeps_its_mode_when_the_date_is_recorded()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.SetRegistryMode(UnixFileMode.UserRead | UnixFileMode.UserWrite);

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldSucceed();
        scenario.RegistryMode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public async Task A_key_of_a_JSON_file_that_holds_an_object_is_refused()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.Write("secrets/app.sops.json", RegistrySetScenario.JsonDocument);
        scenario.Declare("""{"key":"db","file":"secrets/app.sops.json"}""");

        // Act
        var run = await scenario.Run(RegistrySetScenario.NewValue, "registry", "set", "db", "--identity", RegistrySetScenario.Identity);

        // Assert
        run.ShouldFail(2, "secrets/app.sops.json#db holds a list or a map, and one value would replace all of it.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_whose_recipients_are_not_those_of_its_rule_is_refused()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.Write(RegistrySetScenario.File, RegistrySetScenario.DocumentFor(TestRecipients.First, TestRecipients.Third));

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, $"{RegistrySetScenario.File}: its recipients are not exactly its rule's; run 'recipients update {RegistrySetScenario.File}' first.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_stored_value_that_sops_cannot_decrypt_stops_the_command_before_anything_is_written()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.DecryptFails = true;

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, "Nothing was written.");
        scenario.SopsCommands.ShouldBe(["decrypt"]);
        var file = await scenario.ReadFile();
        file.ShouldBe(scenario.Original);
        var registry = await scenario.ReadRegistry();
        registry.ShouldBe(scenario.OriginalRegistry);
    }

    [Fact]
    public async Task An_identity_path_that_looks_like_a_key_is_refused_and_not_repeated()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();

        // Act
        var run = await scenario.Run(RegistrySetScenario.NewValue, "registry", "set", RegistrySetScenario.Key, "--identity", "/keys/AGE-SECRET-KEY-1EXAMPLE");

        // Assert
        run.ShouldFail(2, "dentity");
        run.Error.ShouldNotContain("AGE-SECRET-KEY-1EXAMPLE", StringComparison.Ordinal);
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declared_file_that_no_creation_rule_matches_is_refused()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.Write("other/app.sops.yaml", scenario.Original);
        scenario.Declare($$"""{"key":"{{RegistrySetScenario.Key}}","file":"other/app.sops.yaml"}""");

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, "No creation rule matches this file.");
        scenario.Sops.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declared_file_that_is_not_an_encrypted_document_is_refused()
    {
        // Arrange
        using var scenario = RegistrySetScenario.WithStoredKey();
        scenario.Write(RegistrySetScenario.File, $"{RegistrySetScenario.Key}: plain\n");

        // Act
        var run = await scenario.Set(RegistrySetScenario.NewValue);

        // Assert
        run.ShouldFail(2, RegistrySetScenario.File + ": ");
        scenario.Sops.Requests.ShouldBeEmpty();
    }
}
