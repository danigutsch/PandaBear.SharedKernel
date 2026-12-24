using System.Text;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests <c>adopt-candidate</c>, which moves a consumer repository to a published candidate, against a fake release.</summary>
public sealed class CandidateAdoptionTests
{
    private const string New = CandidateStagingScope.Version;
    private const string Old = CandidateAdoptionScenario.PreviousVersion;

    [Fact]
    public async Task Adoption_moves_the_pin_the_versions_and_the_lock_files_and_a_second_run_changes_nothing()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();

        // Act
        var first = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");
        var adopted = consumer.Files();
        var pin = await File.ReadAllBytesAsync(consumer.Scope.PinPath, TestContext.Current.CancellationToken);
        var second = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        first.ShouldSucceed();
        first.Error.ShouldBe(string.Empty, userMessage: "No file names the previous version, and the SDK pins agree.");
        pin.ShouldBe(consumer.Release, "The pin is the release's candidate.json, byte for byte.");
        var props = adopted["Directory.Packages.props"];
        props.ShouldContain($"<SharedKernelVersion>{New}</SharedKernelVersion>", StringComparison.Ordinal);
        props.ShouldContain($"Include=\"PandaBear.SharedKernel.IO\" Version=\"{New}\"", StringComparison.Ordinal);
        props.ShouldContain($"Include=\"Other.Package\" Version=\"{Old}0\"", StringComparison.Ordinal, "A longer version that starts with the previous one is another version.");
        var tools = adopted[".config/dotnet-tools.json"];
        tools.ShouldContain($"\"pandabear.sharedkernel.ci.tool\": {{\n      \"version\": \"{New}\",\n      \"commands\": [ \"ci\" ],", StringComparison.Ordinal, "Only the version changes; the layout stays.");
        tools.ShouldContain($"\"PandaBear.SharedKernel.RepoConfig.Tool\": {{ \"version\": \"{New}\"", StringComparison.Ordinal, "Every SharedKernel tool moves, whatever version it had.");
        tools.ShouldContain("\"aspire.cli\": {\n      \"version\": \"17.0.1\"", StringComparison.Ordinal, "Another tool keeps its version.");
        consumer.Dotnet.Take(2).ShouldBe(
            [
                "restore Consumer.slnx --force-evaluate",
                "restore src/App/App.csproj -p:PublishProfile=linux-x64 --force-evaluate",
            ],
            "The solution and each publish profile get their lock files regenerated.");
        adopted["src/App/packages.lock.json"].ShouldBe(CandidateAdoptionScenario.Lock(New), "The versions move before the restore.");
        adopted["src/App/packages.linux-x64.lock.json"].ShouldBe(CandidateAdoptionScenario.Lock(New));
        foreach (var name in consumer.Scope.PackageNames)
        {
            File.Exists(Path.Combine(consumer.Scope.Output, name)).ShouldBeTrue();
        }

        second.ShouldSucceed();
        consumer.Files().ShouldBe(adopted, "A second run changes nothing.");
        second.Output.ShouldContain($".config/sharedkernel-candidate.json: already {New}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_force_the_command_lists_the_changes_and_writes_nothing()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        var before = consumer.Files();

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        consumer.Files().ShouldBe(before);
        consumer.Scope.ShouldHaveNoOutput("A preview stages nothing.");
        consumer.Dotnet.ShouldBeEmpty();
        result.Output.ShouldContain($".config/sharedkernel-candidate.json: {Old} to {New}", StringComparison.Ordinal);
        result.Output.ShouldContain("Directory.Packages.props: 2 versions", StringComparison.Ordinal);
        result.Output.ShouldContain(".config/dotnet-tools.json: pandabear.sharedkernel.ci.tool, PandaBear.SharedKernel.RepoConfig.Tool", StringComparison.Ordinal);
        result.Output.ShouldContain("Lock files: Consumer.slnx, src/App/App.csproj (linux-x64)", StringComparison.Ordinal);
        result.Output.ShouldContain("--force", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_package_that_differs_from_the_release_manifest_stops_the_command_before_any_file_changes()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        var before = consumer.Files();
        var tampered = consumer.Scope.PackageNames[0];
        consumer.Server.Set(FakeReleaseServer.AssetUrl(tampered), static () => FakeReleaseServer.Ok(new byte[4096]));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, tampered + " does not match its pinned SHA-256 hash.");
        consumer.Files().ShouldBe(before);
        consumer.Dotnet.ShouldBeEmpty();
        File.Exists(Path.Combine(consumer.Scope.Output, tampered)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_that_names_the_previous_version_after_the_run_is_reported()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Write("docs/pin.md", $"The repository pins {Old}.\n");
        consumer.Write("tools/Other/packages.lock.json", CandidateAdoptionScenario.Lock(Old));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain($"docs/pin.md still names {Old}.", StringComparison.Ordinal);
        result.Error.ShouldContain($"tools/Other/packages.lock.json still names {Old}.", StringComparison.Ordinal);
        result.Error.ShouldNotContain("src/App", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_global_JSON_that_differs_from_the_library_revision_is_reported_and_not_changed()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        const string Library = """{ "sdk": { "version": "10.0.500", "rollForward": "disable" } }""";
        consumer.Server.Set(CandidateAdoptionScenario.LibraryGlobalJsonUrl, static () => FakeReleaseServer.Ok(Encoding.UTF8.GetBytes(Library)));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain("sdk.version 10.0.402 and sdk.rollForward disable", StringComparison.Ordinal);
        result.Error.ShouldContain($"the library at {CandidateStagingScope.Revision} has sdk.version 10.0.500 and sdk.rollForward disable", StringComparison.Ordinal);
        consumer.Read("global.json").ShouldBe(CandidateStagingScope.GlobalJson);
    }

    [Fact]
    public async Task A_library_global_JSON_that_cannot_be_read_is_reported_and_does_not_stop_the_adoption()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Server.Set(CandidateAdoptionScenario.LibraryGlobalJsonUrl, static () => FakeReleaseServer.Status(System.Net.HttpStatusCode.NotFound));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain("global.json was not compared with the library's", StringComparison.Ordinal);
        consumer.Read("Directory.Packages.props").ShouldContain(New, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_release_manifest_of_another_version_is_refused()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        var before = consumer.Files();
        var other = consumer.Scope.CreatePin();
        other["packageVersion"] = Old;
        other["packageSha256"] = new System.Text.Json.Nodes.JsonObject { ["PandaBear.SharedKernel.Results." + Old + ".nupkg"] = new string('b', 64) };
        consumer.Server.Set(FakeReleaseServer.ReleaseUrl("candidate.json"), () => FakeReleaseServer.Ok(Encoding.UTF8.GetBytes(other.ToJsonString())));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, $"is of version {Old}, not {New}.");
        consumer.Files().ShouldBe(before);
    }

    [Fact]
    public async Task A_properties_file_that_names_neither_version_is_reported()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Write("Directory.Packages.props", "<Project />\n");

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain($"Directory.Packages.props names neither {Old} nor {New}; set the version by hand.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "names 2 solutions")]
    [InlineData(false, "names no solution")]
    public async Task Without_exactly_one_solution_at_the_root_the_command_asks_for_one(bool second, string expectedError)
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        if (second)
        {
            consumer.Write("Other.sln", string.Empty);
        }
        else
        {
            File.Delete(Path.Combine(consumer.Scope.Root, "Consumer.slnx"));
        }

        var before = consumer.Files();

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, expectedError);
        result.Error.ShouldContain("--solution", StringComparison.Ordinal);
        consumer.Files().ShouldBe(before);
        consumer.Scope.ShouldHaveNoOutput();
    }

    [Fact]
    public async Task A_named_solution_is_restored_instead_of_the_one_at_the_root()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Write("build/All.slnx", "<Solution />\n");

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force", "--solution", "build/All.slnx");

        // Assert
        result.ShouldSucceed();
        consumer.Dotnet[0].ShouldBe("restore build/All.slnx --force-evaluate");
    }

    [Fact]
    public async Task A_publish_profile_without_exactly_one_project_beside_it_is_refused_before_any_file_changes()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Write("src/App/Second.csproj", "<Project />\n");
        var before = consumer.Files();

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, "src/App/Properties/PublishProfiles/linux-x64.pubxml belongs to no single project");
        consumer.Files().ShouldBe(before);
    }

    [Fact]
    public async Task A_consumer_without_a_pin_gets_one_and_its_versions_are_left_to_the_caller()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        File.Delete(consumer.Scope.PinPath);
        File.Delete(Path.Combine(consumer.Scope.Root, ".config", "dotnet-tools.json"));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        var pin = await File.ReadAllBytesAsync(consumer.Scope.PinPath, TestContext.Current.CancellationToken);
        pin.ShouldBe(consumer.Release);
        result.Output.ShouldContain($".config/sharedkernel-candidate.json: none to {New}", StringComparison.Ordinal);
        result.Error.ShouldContain($"Directory.Packages.props does not name {New}; set the version by hand.", StringComparison.Ordinal);
    }
}
