using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests <c>adopt-candidate</c>, which moves a consumer repository to a published candidate, against a fake release.</summary>
[TestScope(TestScope.Component)]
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

    [Theory]
    [InlineData(CandidateStagingScope.Repository, 0)]
    [InlineData(null, 2)]
    public async Task Without_a_repository_the_one_of_the_current_pin_is_used(string? pinned, int exitCode)
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        var pin = JsonNode.Parse(consumer.Read(".config/sharedkernel-candidate.json"))!.AsObject();
        pin["libraryRepository"] = pinned;
        consumer.Scope.WritePin(pin);

        // Act
        var result = await consumer.AdoptFromPinnedRepository(TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(exitCode, result.Error);
        consumer.Server.Addresses.Length.ShouldBe(pinned is null ? 0 : 2, "The manifest and global.json are read only when the repository is known.");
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
    public async Task With_forgejo_the_library_global_JSON_is_read_from_the_raw_file_of_the_released_revision()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        const string Forge = "https://forge.example";
        const string Raw = Forge + "/" + CandidateStagingScope.Repository + "/raw/commit/" + CandidateStagingScope.Revision + "/global.json";
        var release = $$"""{"assets":[{"name":"candidate.json","browser_download_url":"{{FakeReleaseServer.ReleaseUrl("candidate.json")}}"}]}""";
        consumer.Server.Set(
            Forge + "/api/v1/repos/" + CandidateStagingScope.Repository + "/releases/tags/v" + New,
            () => FakeReleaseServer.Ok(Encoding.UTF8.GetBytes(release)));
        consumer.Server.Set(Raw, static () => FakeReleaseServer.Ok("""{ "sdk": { "version": "10.0.500", "rollForward": "disable" } }"""u8.ToArray()));

        // Act
        var result = await consumer.AdoptWithoutForge(TestContext.Current.CancellationToken, "--forge", Forge);

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain($"the library at {CandidateStagingScope.Revision} has sdk.version 10.0.500", StringComparison.Ordinal);
        consumer.Server.Addresses.ShouldContain(Raw);
        consumer.Server.Addresses.ShouldNotContain(CandidateAdoptionScenario.LibraryGlobalJsonUrl);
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
        other["packageSha256"] = new JsonObject { ["PandaBear.SharedKernel.Results." + Old + ".nupkg"] = new string('b', 64) };
        consumer.Server.Set(FakeReleaseServer.ReleaseUrl("candidate.json"), () => FakeReleaseServer.Ok(Encoding.UTF8.GetBytes(other.ToJsonString())));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, $"is of version {Old}, not {New}.");
        consumer.Files().ShouldBe(before);
    }

    [Fact]
    public async Task A_properties_file_that_names_neither_version_is_reported_and_stops_the_move_before_any_file_changes()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Write("Directory.Packages.props", "<Project />\n");
        var before = consumer.Files();

        // Act
        var preview = await consumer.Adopt(TestContext.Current.CancellationToken);
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        preview.ShouldSucceed();
        preview.Error.ShouldContain($"Directory.Packages.props names neither {Old} nor {New}; set the version by hand.", StringComparison.Ordinal);
        result.ShouldFail(2, $"Directory.Packages.props names neither {Old} nor {New}; set the version by hand.");
        consumer.Files().ShouldBe(before, "The pin would otherwise vouch for packages that the lock files do not hold.");
        consumer.Scope.ShouldHaveNoOutput();
        consumer.Dotnet.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failed_restore_leaves_the_pin_and_a_second_run_completes_the_move()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario { RestoreFails = true };
        var pinBefore = consumer.Read(".config/sharedkernel-candidate.json");

        // Act
        var halted = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");
        var pinAfterHalt = consumer.Read(".config/sharedkernel-candidate.json");
        consumer.RestoreFails = false;
        var completed = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        halted.ShouldFail(2, "dotnet restore failed.");
        pinAfterHalt.ShouldBe(pinBefore, "The pin is written last.");
        File.Exists(consumer.Scope.PinPath + ".adopting").ShouldBeFalse();
        completed.ShouldSucceed();
        var pin = await File.ReadAllBytesAsync(consumer.Scope.PinPath, TestContext.Current.CancellationToken);
        pin.ShouldBe(consumer.Release);
        completed.Output.ShouldContain($"Directory.Packages.props: already {New}", StringComparison.Ordinal);
        consumer.Read("src/App/packages.lock.json").ShouldBe(CandidateAdoptionScenario.Lock(New));
    }

    [Fact]
    public async Task A_link_is_not_followed_when_files_are_searched_for_the_previous_version()
    {
        // Arrange
        if (OperatingSystem.IsWindows())
        {
            // WHY: creating a symbolic link needs a privilege there.
            return;
        }

        using var consumer = new CandidateAdoptionScenario();
        var outside = Path.Combine(consumer.Scope.Base, "outside.txt");
        await File.WriteAllTextAsync(outside, $"pins {Old}\n", TestContext.Current.CancellationToken);
        File.CreateSymbolicLink(Path.Combine(consumer.Scope.Root, "linked.txt"), outside);

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldNotContain("linked.txt", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listed_file_that_is_gone_does_not_fail_a_completed_move()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.AlsoListed.Add("docs/removed.md");

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain($"Adopted {New}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("-p:RestoreConfigFile=evil.config;Y=.sln", false, "must not start with - or @")]
    [InlineData("@responses.slnx", false, "must not start with - or @")]
    [InlineData("-x.csproj|Properties/PublishProfiles/linux.pubxml", true, "must not start with - or @")]
    [InlineData("src/App/Properties/PublishProfiles/a;RestoreSources=evil.pubxml", true, "may hold only letters, digits")]
    public async Task A_file_name_that_dotnet_would_read_as_an_option_is_refused_before_any_file_changes(string listed, bool keepSolution, string expectedError)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(listed);
        using var consumer = new CandidateAdoptionScenario();
        if (!keepSolution)
        {
            File.Delete(Path.Combine(consumer.Scope.Root, "Consumer.slnx"));
        }

        consumer.AlsoListed.AddRange(listed.Split('|'));
        var before = consumer.Files();

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldFail(2, expectedError);
        consumer.Files().ShouldBe(before);
        consumer.Dotnet.ShouldBeEmpty();
    }

    [Fact]
    public async Task Control_characters_of_a_tool_ID_do_not_reach_the_terminal()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Write(".config/dotnet-tools.json", """{"tools":{"PandaBear.SharedKernel.\u001b[31mTool":{"version":"1.0.0"}}}""");

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
        result.Output.ShouldContain("[31mTool", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_git_lists_once_for_each_side_of_a_conflict_counts_once()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.AlsoListed.AddRange(["Consumer.slnx", "Consumer.slnx", "src/App/App.csproj", "src/App/Properties/PublishProfiles/linux-x64.pubxml"]);

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldContain("Lock files: Consumer.slnx, src/App/App.csproj (linux-x64)\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_tools_object_of_the_manifest_is_changed()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        const string manifest = """{"tools":{"PandaBear.SharedKernel.A":{"version":"1"}},"tools":[{"version":"7"}],"other":{"PandaBear.SharedKernel.B":{"version":"8"}}}""";
        consumer.Write(".config/dotnet-tools.json", manifest);

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        consumer.Read(".config/dotnet-tools.json").ShouldBe(manifest.Replace("\"version\":\"1\"", $"\"version\":\"{New}\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("v1.2.3-alpha.4.1")]
    [InlineData("1.2.3+build")]
    [InlineData("1.2.3 ../x")]
    public async Task A_version_that_is_no_package_version_is_refused_without_a_request(string version)
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario { Requested = version };

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(1, "--version requires a package version");
        consumer.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_library_global_JSON_that_is_not_valid_is_reported_and_does_not_stop_the_adoption()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Server.Set(CandidateAdoptionScenario.LibraryGlobalJsonUrl, static () => FakeReleaseServer.Ok("not JSON"u8.ToArray()));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain("global.json was not compared with the library's", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_connection_that_breaks_while_the_library_global_JSON_arrives_is_reported_and_does_not_stop_the_adoption()
    {
        // Arrange
        using var consumer = new CandidateAdoptionScenario();
        consumer.Server.Set(CandidateAdoptionScenario.LibraryGlobalJsonUrl, static () => throw new IOException("The response ended prematurely."));

        // Act
        var result = await consumer.Adopt(TestContext.Current.CancellationToken, "--force");

        // Assert
        result.ShouldSucceed();
        result.Error.ShouldContain("global.json was not compared with the library's: The response ended prematurely.", StringComparison.Ordinal);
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
