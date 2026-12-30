using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="HomeFilesStep"/> refuses, so that it changes no file that it should not.</summary>
[Trait(TestTraitNames.CapabilityName, "HomeFiles")]
public sealed class HomeFilesSafetyTests
{
    [Fact]
    public async Task A_target_that_changed_after_it_was_read_is_kept()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "new").WithInstalled("target", "old");
        ComputedFileKind racing = new(context =>
        {
            home.WithInstalled("target", "edited meanwhile");
            return context.Source;
        });
        var step = home.Step(new HomeFilesDeclaration([new HomeFile("source", "target", "racing")]), new Dictionary<string, IHomeFileKind> { ["racing"] = racing });

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldBe("error: target changed after it was read, and was kept. Run the command again.");
        home.Installed("target").ShouldBe("edited meanwhile");
    }

    [Fact]
    public async Task A_problem_of_a_later_file_stops_the_step_before_the_first_change()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("second"));
        var step = home.WithSource("source", "new").Step(new HomeFile("source", "first", "managed"), new HomeFile("source", "second", "managed"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        report.Steps[0].Observed.Reason!.ShouldStartWith("second: There is no regular file with this name", StringComparison.Ordinal);
        File.Exists(home.PathOf("first")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_in_the_place_of_a_directory_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "new").WithInstalled("directory", "a file").Step(new HomeFile("source", "directory/target", "managed"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        home.Installed("directory").ShouldBe("a file");
    }

    [Fact]
    public async Task A_missing_source_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.Step(new HomeFile("missing", "target", "managed"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason!.ShouldStartWith("target: The source missing cannot be read: ", StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public async Task A_link_in_the_place_of_the_target_is_not_followed()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "new").WithInstalled("other", "kept");
        File.CreateSymbolicLink(home.PathOf("target"), home.PathOf("other"));

        // Act
        var report = await StepRun.Apply(home.Step(new HomeFile("source", "target", "managed")));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        home.Installed("other").ShouldBe("kept");
    }

    [SymbolicLinkFact]
    public async Task A_link_on_the_way_to_the_target_is_not_followed()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "new");
        Directory.CreateSymbolicLink(home.PathOf("directory"), home.Assets);

        // Act
        var report = await StepRun.Apply(home.Step(new HomeFile("source", "directory/target", "managed")));

        // Assert
        report.Steps[0].Observed.Kind.ShouldBe(ObservationKind.Blocked);
        File.Exists(Path.Join(home.Assets, "target")).ShouldBeFalse();
    }

    [SymbolicLinkFact]
    public async Task A_source_that_is_a_link_is_not_read()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("outside", "text");
        File.CreateSymbolicLink(Path.Join(home.Assets, "source"), home.PathOf("outside"));

        // Act
        var observation = await StepRun.Plan(home.Step(new HomeFile("source", "target", "managed")));

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_home_directory_behind_a_link_is_refused()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "new");
        var link = Path.Join(home.Assets, "home-link");
        Directory.CreateSymbolicLink(link, home.Home);
        HomeFilesStep step = new(new HomeFilesDeclaration([new HomeFile("source", "target", "managed")]), home.Assets, link);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_target_with_a_second_name_is_kept()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "new").WithInstalled("other", "kept");
        File.CreateHardLink(home.PathOf("target"), home.PathOf("other"));

        // Act
        var observation = await StepRun.Plan(home.Step(new HomeFile("source", "target", "managed")));

        // Assert
        observation.Reason!.ShouldContain("has several names (hard links)", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_directory_that_others_can_write_to_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "new").WithInstalled("directory/other", "text");
        File.SetUnixFileMode(home.PathOf("directory"), HomeFileModes.OwnerOnlyDirectory | UnixFileMode.OtherWrite);

        // Act
        var observation = await StepRun.Plan(home.Step(new HomeFile("source", "directory/target", "managed")));

        // Assert
        observation.Reason!.ShouldContain("no other account may write to it", StringComparison.Ordinal);
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_change_waits_for_no_lock_of_another_command()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "new").Step(new HomeFile("source", "target", "managed"));
        using var other = LinuxHeldDirectory.Open(home.Home);
        other.TryLock().ShouldBeTrue();

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldBe("error: Another command is changing this home directory. Run this one again when it has ended.");
        File.Exists(home.PathOf("target")).ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Another_entry_with_the_name_of_a_link_is_kept(bool isLink)
    {
        // Arrange
        using HomeScenario home = new();
        if (isLink)
        {
            Directory.CreateDirectory(home.PathOf("bin"));
            File.CreateSymbolicLink(home.PathOf("bin/tool"), "/missing/other");
        }
        else
        {
            home.WithInstalled("bin/tool", "own");
        }

        var step = home.Step(new HomeFilesDeclaration([], linkDirectory: "bin", links: [new HomeLink("tool", "/opt/example/tool")]));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("bin/tool: Another entry has the name of the link, and was kept. Move it away first.");
    }

    [Fact]
    public void Without_open_directories_the_path_is_checked_and_created()
    {
        // Arrange
        using HomeScenario home = new();
        HomeDescent descent = new(home.Home, RepositoryPath.Parse("one/two/target"), AllowsGroupWrite: true);

        // Act
        using var missing = PathHomeDescent.Find(descent);
        using var created = PathHomeDescent.Create(descent);

        // Assert
        missing.ShouldBeNull();
        created.Path.ShouldBe(Path.GetFullPath(home.PathOf("one/two/target")));
        Directory.Exists(home.PathOf("one/two")).ShouldBeTrue();
    }

    [Fact]
    public void Without_open_directories_a_file_on_the_way_is_refused()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("one", "a file");
        HomeDescent descent = new(home.Home, RepositoryPath.Parse("one/target"), AllowsGroupWrite: true);
        Action find = () => PathHomeDescent.Find(descent)?.Dispose();

        // Act, Assert
        find.ShouldThrow<IOException>().Message.ShouldEndWith("is not a directory.", StringComparison.Ordinal);
    }

    [SymbolicLinkFact]
    public void Without_open_directories_a_link_on_the_way_is_refused()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("real"));
        Directory.CreateSymbolicLink(home.PathOf("one"), home.PathOf("real"));
        HomeDescent descent = new(home.Home, RepositoryPath.Parse("one/target"), AllowsGroupWrite: false);
        Action find = () => PathHomeDescent.Find(descent)?.Dispose();

        // Act, Assert
        find.ShouldThrow<InvalidOperationException>().Message.ShouldBe("Symbolic links are not followed in repository paths.");
    }

    [SymbolicLinkFact]
    public void Without_open_directories_a_link_in_the_place_of_the_entry_is_found_only_when_the_entry_is_a_link()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("one"));
        File.CreateSymbolicLink(home.PathOf("one/target"), "/opt/example/tool");
        HomeDescent descent = new(home.Home, RepositoryPath.Parse("one/target"), AllowsGroupWrite: true);
        Action file = () => PathHomeDescent.Find(descent)?.Dispose();

        // Act
        using var link = PathHomeDescent.Find(descent with { IsLink = true });

        // Assert
        link.ShouldNotBeNull().Path.ShouldBe(Path.GetFullPath(home.PathOf("one/target")));
        file.ShouldThrow<InvalidOperationException>().Message.ShouldBe("Symbolic links are not followed in repository paths.");
    }

    [SymbolicLinkFact]
    public void Without_open_directories_a_link_directly_in_the_home_directory_is_found()
    {
        // Arrange
        using HomeScenario home = new();
        File.CreateSymbolicLink(home.PathOf("target"), "/opt/example/tool");
        HomeDescent descent = new(home.Home, RepositoryPath.Parse("target"), AllowsGroupWrite: true) { IsLink = true };

        // Act
        using var link = PathHomeDescent.Find(descent);

        // Assert
        link.ShouldNotBeNull().Path.ShouldBe(Path.GetFullPath(home.PathOf("target")));
    }

    [SymbolicLinkFact]
    public void Without_open_directories_a_link_on_the_way_to_a_link_is_refused()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("real"));
        Directory.CreateSymbolicLink(home.PathOf("one"), home.PathOf("real"));
        HomeDescent descent = new(home.Home, RepositoryPath.Parse("one/target"), AllowsGroupWrite: true) { IsLink = true };
        Action find = () => PathHomeDescent.Find(descent)?.Dispose();

        // Act, Assert
        find.ShouldThrow<InvalidOperationException>().Message.ShouldBe("Symbolic links are not followed in repository paths.");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("//")]
    [InlineData("/.")]
    public void Without_open_directories_a_home_directory_that_is_a_link_is_refused(string end)
    {
        // Arrange
        using HomeScenario home = new();
        var link = home.PathOf("link");
        Directory.CreateSymbolicLink(link, home.Home);
        HomeDescent descent = new(link + end, RepositoryPath.Parse("target"), AllowsGroupWrite: true);
        Action find = () => PathHomeDescent.Find(descent)?.Dispose();

        // Act, Assert
        find.ShouldThrow<IOException>().Message.ShouldBe($"{link} is not a directory.");
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void Without_open_directories_the_path_names_the_directory_that_was_checked()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("real/inner"));
        Directory.CreateSymbolicLink(home.PathOf("link"), home.PathOf("real/inner"));
        HomeDescent descent = new(Path.Join(home.Home, "link", ".."), RepositoryPath.Parse("target"), AllowsGroupWrite: true);

        // Act
        using var found = PathHomeDescent.Find(descent);

        // Assert
        found.ShouldNotBeNull().Path.ShouldBe(home.PathOf("target"));
    }
}
