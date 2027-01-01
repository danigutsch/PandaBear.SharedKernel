using System.Runtime.Versioning;
using SharedKernel.Packages.Review;

using static SharedKernel.Packages.Tool.Tests.Component.SourceRepository;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests that a command that can use <c>sudo</c> starts no program when another account can change what the repository declares.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[SupportedOSPlatform("linux")]
public sealed class UntrustedRepositoryTests
{
    /// <summary>Gets every command that reads the settings, with each place that another account can change.</summary>
    public static MatrixTheoryData<string, string> SettingsPlaces { get; } = new(
        [Settings, ".config", "."],
        ["plan", "apply", "apply --execute", "apply --execute --allow-elevation", "updates --allow-network", "review", "review --allow-network"]);

    /// <summary>Gets every command that can install a file of the repository, with each of these files and their directory.</summary>
    public static MatrixTheoryData<string, string> SourcePlaces { get; } = new([Key, Archive, "files"], ["plan", "apply", "apply --execute --allow-elevation"]);

    /// <summary>Gets every command that can install a file of the repository, with each file that it reads.</summary>
    public static MatrixTheoryData<string, string> LinkedFiles { get; } = new([Settings, Key, Archive], ["plan", "apply", "apply --execute --allow-elevation"]);

    [LinuxTheory]
    [MemberData(nameof(SettingsPlaces))]
    public async Task Settings_that_another_account_can_change_are_refused_before_a_program_runs(string place, string command)
    {
        // Arrange
        using SourceRepository repository = new();
        repository.AllowOthers(place);

        // Act
        var (exitCode, output, error) = await repository.Run(command);

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldBe(string.Empty);
        error.ShouldBe($"{Settings}: {Refusal(place)}");
        repository.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [MemberData(nameof(SourcePlaces))]
    public async Task A_repository_file_that_another_account_can_change_is_refused_before_a_program_runs(string place, string command)
    {
        // Arrange
        using SourceRepository repository = new();
        repository.AllowOthers(place);

        // Act
        var (exitCode, output, error) = await repository.Run(command);

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldBe(string.Empty);
        error.ShouldBe($"{(place == Archive ? Archive : Key)}: {Refusal(place)}");
        repository.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxTheory]
    [MemberData(nameof(LinkedFiles))]
    public async Task A_linked_file_is_refused_before_a_program_runs(string file, string command)
    {
        // Arrange
        using SourceRepository repository = new();
        var path = repository.PathOf(file);
        File.Move(path, path + ".target");
        File.CreateSymbolicLink(path, path + ".target");

        // Act
        var (exitCode, output, error) = await repository.Run(command);

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldBe(string.Empty);
        error.ShouldStartWith(file + ": ", StringComparison.Ordinal);
        error.ShouldContain("Symbolic links are not followed", StringComparison.Ordinal);
        repository.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task An_interactive_review_refuses_settings_that_another_account_can_change()
    {
        // Arrange
        using SourceRepository repository = new();
        repository.AllowOthers(Settings);
        PackageReviewTerminal terminal = new(static () => true, static (_, _) => throw new InvalidOperationException("No review must open."));

        // Act
        var (exitCode, _, error) = await ReviewToolHarness.Run(repository.Root, repository.Runner, terminal, ReviewToolHarness.RefuseNetwork, "review");

        // Assert
        exitCode.ShouldBe(2);
        error.ShouldBe($"{Settings}: {Refusal(Settings)}");
        repository.Runner.Runs.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_root_that_is_reached_through_a_link_is_accepted()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository("""{"version":1,"packages":{}}""");
        using TemporaryDirectory other = new();
        var link = Path.Combine(other.Path, "link");
        Directory.CreateSymbolicLink(link, repository.Path);

        // Act
        var (exitCode, _, error) = await PackagesToolHarness.Run(link, ScriptedProcessRunner.InOrder(), PackagesToolHarness.ResolveAll);

        // Assert
        error.ShouldBe(string.Empty);
        exitCode.ShouldBe(0);
    }

    [LinuxTheory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("apply --execute --allow-elevation")]
    public async Task A_linked_root_that_changes_during_the_run_does_not_exchange_the_repository(string command)
    {
        // Arrange
        using SourceRepository repository = new();
        using TemporaryDirectory other = new();
        var link = Path.Combine(other.Path, "link");
        Directory.CreateSymbolicLink(link, repository.Root);
        var runner = ScriptedProcessRunner.Answering(_ =>
        {
            File.Delete(link);
            Directory.CreateSymbolicLink(link, other.Path);
            return new ProcessOutput(0, "");
        });

        // Act
        var (_, output, error) = await PackagesToolHarness.RunOn(
            link, new PackageHost(new ExecutableMap(PackagesToolHarness.ResolveAll), runner, runner, repository.Root), command?.Split(' ') ?? []);

        // Assert
        var printed = output + error;
        runner.Runs.ShouldNotBeEmpty();
        printed.ShouldContain($"the key file {Key} does not match keySha256", StringComparison.Ordinal);
        printed.ShouldNotContain($"{Key} cannot be read", StringComparison.Ordinal);
    }
}
