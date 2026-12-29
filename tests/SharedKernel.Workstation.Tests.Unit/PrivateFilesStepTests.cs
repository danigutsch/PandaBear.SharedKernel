using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.PrivateScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which values reach which files, with which permissions, and that nothing else ever has a value.</summary>
[Trait(TestTraitNames.CapabilityName, "PrivateFiles")]
[UnsupportedOSPlatform("windows")]
public sealed class PrivateFilesStepTests
{
    [UnixFact]
    public async Task A_delivered_value_is_only_in_its_file()
    {
        // Arrange
        using PrivateScenario scenario = new();
        var step = scenario.Step(Raw);

        // Act
        var plan = await StepRun.Plan(step);
        var isUntouched = Directory.GetFileSystemEntries(scenario.Home.Home).Length == 0;
        var report = await StepRun.Apply(step);

        // Assert
        isUntouched.ShouldBeTrue();
        plan.Descriptions().ShouldBe([$"create {Raw.Target}", $"record the delivery in {Receipt}"]);
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.Installed(Raw.Target).ShouldBe(Secret);
        scenario.Home.Installed(Receipt).ShouldNotContain(Secret, StringComparison.Ordinal);
        scenario.Home.Installed(Receipt).ShouldContain($"\"revision\":\"{Revision}\"", StringComparison.Ordinal);
        await StepRun.ShouldBeSatisfied(step);
    }

    [UnixTheory]
    [InlineData(".config/example/token")]
    [InlineData(Receipt)]
    public async Task Files_and_new_directories_are_for_their_owner_only(string file)
    {
        // Arrange
        using PrivateScenario scenario = new();

        // Act
        _ = await StepRun.Apply(scenario.Step(Raw));

        // Assert
        scenario.Home.ModeOf(file).ShouldBe(HomeFileModes.OwnerOnly);
        scenario.Home.ModeOf(Path.GetDirectoryName(file)!).ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }

    [UnixFact]
    public async Task A_file_that_others_can_read_gets_its_permissions_back()
    {
        // Arrange
        using PrivateScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(Raw));
        File.SetUnixFileMode(scenario.Home.PathOf(Raw.Target), HomeFileModes.OwnerOnly | UnixFileMode.GroupRead);

        // Act
        var isDelivered = await scenario.IsDelivered(Revision, Raw);
        var report = await StepRun.Apply(scenario.Step(Raw));

        // Assert
        isDelivered.ShouldBeFalse();
        report.Steps[0].Observed.Descriptions()[0].ShouldBe($"correct the permissions of {Raw.Target}");
        scenario.Home.ModeOf(Raw.Target).ShouldBe(HomeFileModes.OwnerOnly);
    }

    [UnixTheory]
    [InlineData(null, "")]
    [InlineData("~/.ssh/first.pub", "\tsigningkey = ~/.ssh/first.pub\n")]
    public async Task An_identity_becomes_a_git_configuration_with_quoted_values(string? key, string line)
    {
        // Arrange
        using PrivateScenario scenario = new();
        PrivateFile identity = new(".config/git/identity", "git-identity", "git", signingKeys: key is null ? null : [key]);

        // Act
        _ = await StepRun.Apply(scenario.Step(identity));

        // Assert
        scenario.Home.Installed(identity.Target).ShouldBe($"[user]\n\tname = \"Example \\\"One\\\" \\\\\"\n\temail = \"one@example.invalid\"\n{line}");
        var names = await new GitProgram(scenario.Home.Home).Ask(
            scenario.Home.PathOf(identity.Target), default, ["--get", "user.name"], TestContext.Current.CancellationToken);
        names.ShouldBe(["Example \"One\" \\"]);
    }

    [UnixFact]
    public async Task A_signing_key_of_the_document_comes_before_the_declared_ones()
    {
        // Arrange
        using PrivateScenario scenario = new();
        const string document = """{ "git": { "name": "One", "email": "one@example.invalid", "signingKey": "~/.ssh/own.pub" } }""";
        PrivateFile identity = new("identity", "git-identity", "git", signingKeys: ["~/.ssh/first.pub"]);

        // Act
        _ = await StepRun.Apply(scenario.Step(document, null, identity));

        // Assert
        scenario.Home.Installed("identity").ShouldEndWith("\tsigningkey = \"~/.ssh/own.pub\"\n", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task Members_of_one_file_are_merged_and_the_others_stay()
    {
        // Arrange
        using PrivateScenario scenario = new();
        scenario.Home.WithInstalled("settings.json", """{ "theme": "dark", "token": "old" }""", HomeFileModes.OwnerOnly);

        // Act
        var report = await StepRun.Apply(scenario.Step(
            new PrivateFile("settings.json", "json-member", "service.token", "token"), new PrivateFile("settings.json", "json-member", "service.port", "port")));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.Installed("settings.json").ShouldBe($"{{\n  \"theme\": \"dark\",\n  \"token\": \"{Secret}\",\n  \"port\": 8443\n}}\n");
    }

    [UnixFact]
    public async Task A_file_that_changed_after_it_was_read_is_kept()
    {
        // Arrange
        using PrivateScenario scenario = new();
        PrivateFile member = new("settings.json", "json-member", "service.token", "token");
        scenario.Home.WithInstalled("settings.json", "{}", HomeFileModes.OwnerOnly);

        // Act
        var report = await StepRun.Apply(new InterferingStep(
            scenario.Step(Document(Secret), null, member), () => scenario.Home.WithInstalled("settings.json", """{ "mine": 1 }""")));

        // Assert
        report.Failure().ShouldBe("error: settings.json changed after it was read, and was kept. Run the command again.");
        scenario.Home.Installed("settings.json").ShouldBe("""{ "mine": 1 }""");
    }

    [UnixTheory]
    [InlineData("""{ "service": {} }""", "raw", "The decrypted document has no member service.token.")]
    [InlineData("""{ "service": "disposable-value-7f3a" }""", "raw", "The decrypted document has no member service.token.")]
    [InlineData("""{ "service": { "token": null } }""", "raw", "The member service.token of the decrypted document is null.")]
    [InlineData("""{ "service": { "token": "" } }""", "raw", "The member service.token of the decrypted document must be a text that is not empty.")]
    [InlineData("""{ "service": { "token": ["disposable-value-7f3a"] } }""", "raw", "The member service.token of the decrypted document must be a text that is not empty.")]
    [InlineData("""{ "service": { "token": "disposable-value-7f3a" } }""", "git-identity", "The member service.token of the decrypted document must be an object with name and email.")]
    [InlineData("""{ "service": { "token": { "name": "disposable-value-7f3a" } } }""", "git-identity", "The decrypted document has no member service.token.email.")]
    [InlineData("""{ "service": { "token": { "name": "disposable-value-7f3a\n[core]" } } }""", "git-identity", "The member service.token.name of the decrypted document must be visible text on one line.")]
    [InlineData("""{ "service": { "token": { "name": " " } } }""", "git-identity", "The member service.token.name of the decrypted document must be visible text on one line.")]
    public async Task A_value_that_is_not_usable_is_reported_by_its_name_only(string document, string format, string expected)
    {
        // Arrange
        using PrivateScenario scenario = new();

        // Act
        var observation = await StepRun.Plan(scenario.Step(document, Revision, new PrivateFile("target", format, "service.token")));

        // Assert
        observation.Reason.ShouldBe($"target: {expected}");
    }

    [UnixFact]
    public async Task An_installed_file_that_is_no_JSON_object_is_kept_and_not_quoted()
    {
        // Arrange
        using PrivateScenario scenario = new();
        scenario.Home.WithInstalled("settings.json", $"{{ // {Secret}", HomeFileModes.OwnerOnly);

        // Act
        var observation = await StepRun.Plan(scenario.Step(new PrivateFile("settings.json", "json-member", "service.token", "token")));

        // Assert
        observation.Reason.ShouldBe("settings.json: The installed file is not a JSON object with distinct member names. It was not changed.");
    }

    [UnixFact]
    public async Task A_directory_that_others_can_write_blocks_the_step()
    {
        // Arrange
        using PrivateScenario scenario = new();
        Directory.CreateDirectory(scenario.Home.PathOf(".config"));
        File.SetUnixFileMode(scenario.Home.PathOf(".config"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherWrite);

        // Act
        var observation = await StepRun.Plan(scenario.Step(Raw));

        // Assert
        observation.Reason!.ShouldContain("no other account may write to it", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_link_on_the_way_is_not_followed()
    {
        // Arrange
        using PrivateScenario scenario = new();
        var outside = Directory.CreateDirectory(Path.Join(scenario.Home.Assets, "outside")).FullName;
        Directory.CreateSymbolicLink(scenario.Home.PathOf(".config"), outside);

        // Act
        var report = await StepRun.Apply(scenario.Step(Raw));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        Directory.GetFileSystemEntries(outside).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not JSON disposable-value-7f3a")]
    [InlineData("[\"disposable-value-7f3a\"]")]
    [InlineData("""{ "disposable-value-7f3a": 1, "disposable-value-7f3a": 2 }""")]
    public void A_document_that_is_no_object_is_refused_without_quoting_it(string json)
    {
        // Arrange
        using PrivateScenario scenario = new();
        Action parse = () => _ = scenario.Parse(json);

        // Act, Assert
        parse.ShouldThrow<InvalidOperationException>().Message.ShouldBe("The decrypted document is not a JSON object with distinct member names.");
    }
}
