using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.AgentSettingsScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that the settings of an agent never lose an installed entry while nothing decides the host that <c>$host</c> stands for.</summary>
[Trait(TestTraitNames.CapabilityName, "AgentSettings")]
[UnsupportedOSPlatform("windows")]
public sealed class AgentHostLossTests
{
    private const string Json = "json-settings";
    private const string Codex = "codex-settings";
    private const string Delivery = "it is no raw file of privateFiles that the receipt lists as delivered and unchanged. Deliver it with converge, or with private-files apply and a revision.";
    private const string NoHost = "the file does not hold one exact DNS name with a dot, and nothing else. Deliver such a name.";
    private const string Missing = "the file is missing. Write the host into it, or leave it empty to remove the host.";

    private static readonly PrivateFile File = new(HostFile, PrivateFile.Raw, "service.token");

    [UnixTheory]
    [InlineData(Json, "without private files", Missing)]
    [InlineData(Codex, "without private files", Missing)]
    [InlineData(Json, "never delivered", Delivery)]
    [InlineData(Codex, "never delivered", Delivery)]
    [InlineData(Json, "without a receipt", Delivery)]
    [InlineData(Json, "removed", Delivery)]
    [InlineData(Json, "edited", Delivery)]
    [InlineData(Json, "no host", NoHost)]
    public async Task An_installed_host_stays_while_nothing_decides_it(string kind, string state, string reason)
    {
        // Arrange
        using AgentSettingsScenario agent = new(kind);
        using PrivateScenario secrets = new() { Home = agent.Home };
        agent.Home.PrivateFiles = state == "without private files" ? null : PrivateScenario.Declaration(File);
        if (state is not ("without private files" or "never delivered"))
        {
            _ = await StepRun.Apply(secrets.Step(
                PrivateScenario.Document(state == "no host" ? "disposable value" : "forge.example.test"), state == "without a receipt" ? null : PrivateScenario.Revision, File));
        }

        if (state is "removed" or "edited")
        {
            System.IO.File.Delete(agent.Home.PathOf(HostFile));
        }

        if (state == "edited")
        {
            agent.WithHost("other.example.test");
        }

        var installed = agent.InstalledNetwork;
        agent.Declaring(agent.NetworkSource).WithInstalled(installed);

        // Act
        var plan = await StepRun.Plan(agent.Step());
        var apply = await StepRun.Apply(agent.Step());

        // Assert
        plan.Reason.ShouldBe($"{Target}: The list network.domains would lose \"forge.example.test\", because nothing decides the entry of $host for {HostFile}: {reason}");
        apply.Steps[0].Observed.Reason.ShouldBe(plan.Reason);
        agent.Home.Installed(Target).ShouldBe(installed);
    }

    [UnixTheory]
    [InlineData(Json)]
    [InlineData(Codex)]
    public async Task A_delivered_line_break_removes_the_host(string kind)
    {
        // Arrange
        using AgentSettingsScenario agent = new(kind);
        using PrivateScenario secrets = new() { Home = agent.Home };
        _ = await StepRun.Apply(secrets.Step(PrivateScenario.Document("\\n"), PrivateScenario.Revision, File));
        agent.Home.PrivateFiles = PrivateScenario.Declaration(File);
        agent.Declaring(agent.NetworkSource).WithInstalled(agent.InstalledNetwork);

        // Act
        var settings = await agent.Apply();

        // Assert
        settings.ShouldContain("public.example.test", StringComparison.Ordinal);
        settings.ShouldNotContain("forge.example.test", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(Json)]
    [InlineData(Codex)]
    public async Task A_missing_file_that_loses_nothing_is_a_note(string kind)
    {
        // Arrange
        using AgentSettingsScenario agent = new(kind);
        agent.Declaring(agent.NetworkSource).WithInstalled(agent.InstalledNetwork.Replace(", \"forge.example.test\"", string.Empty, StringComparison.Ordinal));
        var step = agent.Step();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason ?? report.Failure());
        step.Notes.ShouldBe([$"{Target}: the entry of $host for {HostFile} was left out, because the file is missing."]);
    }

    [UnixFact]
    public async Task A_list_that_only_gets_entries_loses_none()
    {
        // Arrange
        using AgentSettingsScenario agent = new(Json);
        agent.Declaring("""{"add":{"network":{"domains":[{"$host":".config/example/agent-host"}]}}}""").WithInstalled(agent.InstalledNetwork);
        var step = agent.Step();

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Descriptions().ShouldBe([$"correct the permissions of {Target}"]);
        step.Notes.ShouldHaveSingleItem();
    }

    [UnixTheory]
    [InlineData("""{"rules":[{"to":["forge.example.test"]}]}""", """{"set":{"rules":[{"to":[{"$host":".config/example/agent-host"}]}]}}""", "rules would lose {\"to\":[\"forge.example.test\"]}")]
    [InlineData("""{"rules":"forge.example.test"}""", """{"set":{"rules":[{"$host":".config/example/agent-host"}]}}""", "rules would lose \"forge.example.test\"")]
    public async Task An_entry_in_another_shape_stays_too(string installed, string source, string expected)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Json);
        agent.Declaring(source).WithInstalled(installed);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldStartWith($"{Target}: The list {expected}, because", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("network.domains = ['forge.example.test']\n", true)]
    [InlineData("network.domains = [\n  'public.example.test', # mine, [\n  \"forge.example.test\", # why\n]\n", true)]
    [InlineData("network = { domains = [\"forge.example.test\"] }\n", true)]
    [InlineData("[profiles.a.network]\ndomains = [\"forge.example.test\"]\n", true)]
    [InlineData("[network]\ndomains = [ 'public.example.test', ] # mine\n", false)]
    [InlineData("[network]\ndomains = [\"public\\u002eexample.test\"]\n", false)]
    [InlineData("network = { other = true }\n", false)]
    [InlineData("[other]\ndomains = [\"forge.example.test\"]\n", false)]
    public async Task Every_spelling_of_an_installed_entry_of_codex_counts(string installed, bool isLost)
    {
        // Arrange
        using AgentSettingsScenario agent = new(Codex);
        agent.Declaring(agent.NetworkSource).WithInstalled(installed);

        // Act
        var observation = await StepRun.Plan(agent.Step());

        // Assert
        observation.Kind.ShouldBe(isLost ? ObservationKind.Blocked : ObservationKind.Changes, observation.Reason ?? string.Empty);
    }
}
