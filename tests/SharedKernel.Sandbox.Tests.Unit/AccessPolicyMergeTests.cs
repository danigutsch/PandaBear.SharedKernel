namespace SharedKernel.Sandbox.Tests.Unit;

/// <summary>Tests the merge of the settings that close access instead of opening it.</summary>
[Trait(TestTraitNames.CapabilityName, "Sandbox")]
public sealed class AccessPolicyMergeTests
{
    [Fact]
    public void The_sandbox_and_its_automatic_approval_are_turned_on_once()
    {
        // Arrange
        FakeSettingsDocument document = new();
        var desired = TestSettings.Desired() with { EnableSandbox = true, AutoAllowSandboxedCommands = true };

        // Act
        var plan = SettingsMerger.Plan(desired, document);
        var second = SettingsMerger.Plan(desired, document);

        // Assert
        plan.Changes.ShouldBe(
        [
            new SettingsChange(SettingsChangeKind.Set, "@Enabled", "true"),
            new SettingsChange(SettingsChangeKind.Set, "@AutoAllowSandboxedCommands", "true"),
        ]);
        second.Changes.ShouldBeEmpty();
    }

    [Fact]
    public void A_flag_that_is_not_a_boolean_is_not_replaced()
    {
        // Arrange
        FakeSettingsDocument document = new();
        document.Flags[SandboxSetting.Enabled] = null;

        // Act
        var plan = () => SettingsMerger.Plan(TestSettings.Desired() with { EnableSandbox = true }, document);

        // Assert
        plan.ShouldThrow<InvalidOperationException>().Message.ShouldBe("fake.json: @Enabled must be a boolean.");
    }

    [Fact]
    public void Undeclared_access_is_removed_and_other_lists_are_kept()
    {
        // Arrange
        var document = new FakeSettingsDocument { Flag = true }
            .With(SandboxSetting.AllowedDomains, "old.example.invalid", "KEPT.example.invalid")
            .With(SandboxSetting.ExcludedCommands, "docker *")
            .With(SandboxSetting.AllowWrite, "./by-hand");
        var desired = TestSettings.Desired(domains: ["kept.example.invalid"]) with { RemoveUndeclaredAccess = true };

        // Act
        var plan = SettingsMerger.Plan(desired, document);

        // Assert
        document.Entries(SandboxSetting.AllowedDomains).ShouldBe(["KEPT.example.invalid"]);
        document.Entries(SandboxSetting.ExcludedCommands).ShouldBeEmpty();
        document.Entries(SandboxSetting.AllowWrite).ShouldBe(["./by-hand"]);
        document.Flag.ShouldBe(false);
        plan.Changes.ShouldContain(new SettingsChange(SettingsChangeKind.Set, "@AllowAllUnixSockets", "false"));
        plan.Changes.ShouldHaveCount(3);
        plan.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Undeclared_access_of_another_type_is_refused()
    {
        // Arrange
        FakeSettingsDocument document = new() { Flag = null };

        // Act
        var plan = () => SettingsMerger.Plan(TestSettings.Desired() with { RemoveUndeclaredAccess = true }, document);

        // Assert
        plan.ShouldThrow<InvalidOperationException>().Message.ShouldBe("fake.json: @AllowAllUnixSockets must be a boolean.");
    }

    [Fact]
    public void Denied_tools_are_added_after_the_entries_of_the_file()
    {
        // Arrange
        var document = new FakeSettingsDocument().With(SandboxSetting.DeniedTools, "WebFetch");

        // Act
        SettingsMerger.Plan(TestSettings.Desired() with { DeniedTools = ["Read(~/.ssh)"] }, document);

        // Assert
        document.Entries(SandboxSetting.DeniedTools).ShouldBe(["WebFetch", "Read(~/.ssh)"]);
    }

    [Fact]
    public void Git_settings_are_appended_after_those_of_the_file()
    {
        // Arrange
        var document = new FakeSettingsDocument()
            .WithVariable("GIT_CONFIG_COUNT", "1").WithVariable("GIT_CONFIG_KEY_0", "color.ui").WithVariable("GIT_CONFIG_VALUE_0", "never");
        var desired = TestSettings.Desired() with { GitConfiguration = TestSettings.Signing("~/keys/agent.pub") };

        // Act
        SettingsMerger.Plan(desired, document);
        var second = SettingsMerger.Plan(desired, document);

        // Assert
        document.Variables.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}").ShouldBe(
        [
            "GIT_CONFIG_COUNT=3",
            "GIT_CONFIG_KEY_0=color.ui",
            "GIT_CONFIG_KEY_1=gpg.format",
            "GIT_CONFIG_KEY_2=user.signingkey",
            "GIT_CONFIG_VALUE_0=never",
            "GIT_CONFIG_VALUE_1=ssh",
            "GIT_CONFIG_VALUE_2=~/keys/agent.pub",
        ]);
        second.Changes.ShouldBeEmpty();
    }

    [Fact]
    public void A_git_setting_of_the_file_keeps_its_value_and_is_reported()
    {
        // Arrange
        var document = new FakeSettingsDocument()
            .WithVariable("GIT_CONFIG_COUNT", "2")
            .WithVariable("GIT_CONFIG_KEY_0", "USER.signingkey").WithVariable("GIT_CONFIG_VALUE_0", "old")
            .WithVariable("GIT_CONFIG_KEY_1", "gpg.format").WithVariable("GIT_CONFIG_VALUE_1", "ssh");

        // Act
        var plan = SettingsMerger.Plan(TestSettings.Desired() with { GitConfiguration = TestSettings.Signing("new") }, document);

        // Assert
        document.Variables["GIT_CONFIG_COUNT"].ShouldBe("2");
        document.Variables["GIT_CONFIG_VALUE_0"].ShouldBe("old");
        plan.Changes.ShouldBeEmpty();
        plan.Warnings.ShouldBe(["@Environment.GIT_CONFIG_VALUE_0 gives user.signingkey a different value; the tool leaves it as it is."]);
    }

    [Fact]
    public void Only_the_last_place_of_a_git_setting_counts_as_its_value()
    {
        // Arrange
        var document = new FakeSettingsDocument()
            .WithVariable("GIT_CONFIG_COUNT", "2")
            .WithVariable("GIT_CONFIG_KEY_0", "gpg.format").WithVariable("GIT_CONFIG_VALUE_0", "openpgp")
            .WithVariable("GIT_CONFIG_KEY_1", "gpg.format").WithVariable("GIT_CONFIG_VALUE_1", "ssh");
        var desired = TestSettings.Desired() with { GitConfiguration = new Dictionary<string, string> { ["gpg.format"] = "ssh" } };

        // Act
        var plan = SettingsMerger.Plan(desired, document);

        // Assert
        plan.Changes.ShouldBeEmpty();
        plan.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_sandbox_that_the_file_turns_off_is_turned_on_with_a_warning()
    {
        // Arrange
        FakeSettingsDocument document = new();
        document.Flags[SandboxSetting.Enabled] = false;

        // Act
        var plan = SettingsMerger.Plan(TestSettings.Desired() with { EnableSandbox = true }, document);

        // Assert
        plan.Changes.ShouldBe([new SettingsChange(SettingsChangeKind.Set, "@Enabled", "true")]);
        plan.Warnings.ShouldBe(["@Enabled is explicitly false in the file; the tool replaces it, because the configuration requires the sandbox."]);
    }

    [Fact]
    public void An_automatic_approval_that_the_file_turns_off_stays_off_with_a_warning()
    {
        // Arrange
        FakeSettingsDocument document = new();
        document.Flags[SandboxSetting.AutoAllowSandboxedCommands] = false;

        // Act
        var plan = SettingsMerger.Plan(TestSettings.Desired() with { AutoAllowSandboxedCommands = true }, document);

        // Assert
        plan.Changes.ShouldBeEmpty();
        plan.Warnings.ShouldBe(["@AutoAllowSandboxedCommands is explicitly false in the file; the tool leaves it as it is."]);
    }

    [Theory]
    [InlineData("GIT_CONFIG_COUNT", "many")]
    [InlineData("GIT_CONFIG_COUNT", "10001")]
    [InlineData("GIT_CONFIG_COUNT", null)]
    [InlineData("GIT_CONFIG_KEY_0", "color.ui")]
    [InlineData("GIT_CONFIG_VALUE_0", "never")]
    public void Git_variables_that_would_be_misread_or_replaced_are_refused(string name, string? value)
    {
        // Arrange
        var document = new FakeSettingsDocument().WithVariable(name, value);

        // Act
        var plan = () => SettingsMerger.Plan(TestSettings.Desired() with { GitConfiguration = TestSettings.Signing("key") }, document);

        // Assert
        plan.ShouldThrow<InvalidOperationException>().Message.ShouldContain(name, StringComparison.Ordinal);
    }
}
