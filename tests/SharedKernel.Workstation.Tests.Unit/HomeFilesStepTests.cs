using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which content and which permissions <see cref="HomeFilesStep"/> gives the files of a home directory.</summary>
[Trait(TestTraitNames.CapabilityName, "HomeFiles")]
public sealed class HomeFilesStepTests
{
    private const UnixFileMode Readable = HomeFileModes.OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode Executable = Readable | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    [Fact]
    public async Task A_plan_reports_a_missing_file_and_changes_nothing()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("tool.conf", "new").Step(new HomeFile("tool.conf", ".config/tool/tool.conf", "managed"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Descriptions().ShouldBe(["create .config/tool/tool.conf"]);
        Directory.GetFileSystemEntries(home.Home).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("managed", "new")]
    [InlineData("merge-json", "{\"a\":1}")]
    [InlineData("template", "text")]
    [InlineData("line", "source it\n")]
    public async Task An_applied_file_needs_no_further_change(string kind, string source)
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", source).Step(new HomeFile("source", "directory/target", kind));

        // Act
        var report = await StepRun.Apply(step);
        var observation = await StepRun.Plan(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
        home.Installed("directory/target").ShouldNotBeEmpty();
    }

    [Fact]
    public async Task A_managed_file_with_another_content_is_replaced()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "new").WithInstalled("target", "old").Step(new HomeFile("source", "target", "managed"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Steps[0].Observed.Descriptions().ShouldBe(["update target"]);
        home.Installed("target").ShouldBe("new");
    }

    [Fact]
    public async Task A_file_to_create_is_left_alone_when_it_exists()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "new").WithInstalled("target", "mine").Step(new HomeFile("source", "target", "create"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
        home.Installed("target").ShouldBe("mine");
    }

    [Fact]
    public async Task A_template_gets_its_variables_and_the_home_directory()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "{{home}}/{{name}} {{ spaced }} {{name}}");
        var step = home.Step(new HomeFilesDeclaration(
            [new HomeFile("source", "target", "template")], new Dictionary<string, string> { ["name"] = "{{home}}" }));

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        home.Installed("target").ShouldBe($"{home.Home}/{{{{home}}}} {{{{ spaced }}}} {{{{home}}}}");
    }

    [Fact]
    public async Task An_unknown_variable_blocks_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "secret text {{missing}}").Step(new HomeFile("source", "target", "template"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Blocked);
        observation.Reason.ShouldBe("target: The template uses the variable missing, which is not declared.");
    }

    [Fact]
    public async Task Merged_JSON_keeps_the_members_that_the_source_does_not_declare()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", """{ "theme": "dark", "nested": { "a": 1 } }""")
            .WithInstalled("target", """{ "own": [1, 2], "theme": "light", "nested": { "b": 2 } }""");

        // Act
        _ = await StepRun.Apply(home.Step(new HomeFile("source", "target", "merge-json")));

        // Assert
        home.Installed("target").ReplaceLineEndings("").Replace(" ", "", StringComparison.Ordinal)
            .ShouldBe("""{"own":[1,2],"theme":"dark","nested":{"a":1}}""");
    }

    [Theory]
    [InlineData("{ \"token\": \"synthetic-secret\"")]
    [InlineData("[\"synthetic-secret\"]")]
    [InlineData("{ \"synthetic-secret\": 1, \"synthetic-secret\": 2 }")]
    public async Task Installed_JSON_that_cannot_be_merged_is_kept_and_not_quoted(string installed)
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "{}").WithInstalled("target", installed).Step(new HomeFile("source", "target", "merge-json"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("target: The installed file is not a JSON object with distinct member names. It was not changed.");
        home.Installed("target").ShouldBe(installed);
    }

    [Theory]
    [InlineData("", "source it\n")]
    [InlineData("first", "first\nsource it\n")]
    [InlineData("first\r\nsecond\r\n", "first\r\nsecond\r\nsource it\r\n")]
    [InlineData("source it\r\nlast", "source it\r\nlast")]
    [InlineData("source it", "source it")]
    public async Task A_line_is_added_once_with_the_line_ending_of_the_file(string installed, string expected)
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "source it\n").WithInstalled("target", installed).Step(new HomeFile("source", "target", "line"));

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        home.Installed("target").ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("one\ntwo\n")]
    [InlineData("one\n\n")]
    public async Task A_line_source_with_another_number_of_lines_blocks_the_step(string source)
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", source).Step(new HomeFile("source", "target", "line"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("target: The source of a line must hold exactly one line of text.");
    }

    [Fact]
    public async Task Text_in_another_encoding_is_not_changed()
    {
        // Arrange
        using HomeScenario home = new();
        await File.WriteAllBytesAsync(home.PathOf("target"), [0xFF, 0xFE, 0x41], TestContext.Current.CancellationToken);
        var step = home.WithSource("source", "line").Step(new HomeFile("source", "target", "line"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("target: The file is not UTF-8 text.");
    }

    [UnixTheory]
    [InlineData("managed", false, Readable)]
    [InlineData("managed", true, Executable)]
    [InlineData("private", false, HomeFileModes.OwnerOnly)]
    [InlineData("create", false, HomeFileModes.OwnerOnly)]
    [InlineData("merge-json", false, HomeFileModes.OwnerOnly)]
    [InlineData("line", false, Readable)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_created_file_has_the_permissions_of_its_kind_in_owner_only_directories(string kind, bool isExecutable, UnixFileMode expected)
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "{}").Step(new HomeFile("source", "one/two/target", kind, isExecutable));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        home.ModeOf("one/two/target").ShouldBe(expected);
        home.ModeOf("one").ShouldBe(HomeFileModes.OwnerOnlyDirectory);
        home.ModeOf("one/two").ShouldBe(HomeFileModes.OwnerOnlyDirectory);
    }

    [UnixTheory]
    [InlineData("managed", Readable)]
    [InlineData("private", HomeFileModes.OwnerOnly)]
    [InlineData("merge-json", HomeFileModes.OwnerOnly)]
    [InlineData("line", Readable)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_replaced_file_does_not_keep_wider_permissions(string kind, UnixFileMode expected)
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "{\"a\":1}")
            .WithInstalled("target", "{}", Readable | HomeFileModes.WritableByOthers)
            .Step(new HomeFile("source", "target", kind));

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        home.ModeOf("target").ShouldBe(expected);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Wider_permissions_of_a_private_file_are_corrected_without_new_content()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "same").WithInstalled("target", "same", Readable).Step(new HomeFile("source", "target", "private"));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Steps[0].Observed.Descriptions().ShouldBe(["correct the permissions of target"]);
        home.ModeOf("target").ShouldBe(HomeFileModes.OwnerOnly);
    }

    [UnixFact]
    public async Task An_alias_and_a_link_are_created_once()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "#!/bin/sh\n").Step(new HomeFilesDeclaration(
            [new HomeFile("source", "bin/tool", "managed", executable: true, alias: "t")],
            linkDirectory: "bin",
            links: [new HomeLink("other", "/opt/example/other", mayBeMissing: true), new HomeLink("near", "tool")]));

        // Act
        var report = await StepRun.Apply(step);
        var observation = await StepRun.Plan(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(
            ["create bin/tool", "link bin/t to tool", "link bin/other to /opt/example/other", "link bin/near to tool"]);
        new FileInfo(home.PathOf("bin/t")).LinkTarget.ShouldBe("tool");
        new FileInfo(home.PathOf("bin/other")).LinkTarget.ShouldBe("/opt/example/other");
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [UnixTheory]
    [InlineData("tool", "/nonexistent/example/tool")]
    [InlineData("tool", "missing")]
    [InlineData("tool", "dangling")]
    [InlineData("tool", "second")]
    [InlineData("second", "/nonexistent/example/tool")]
    public async Task A_link_that_would_lead_to_nothing_stops_the_step_before_anything_is_written(string name, string target)
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("bin"));
        File.CreateSymbolicLink(home.PathOf("bin/dangling"), "nowhere");
        HomeLink[] links = name == "tool" ? [new HomeLink("tool", target), new HomeLink("second", "tool")] : [new HomeLink("second", target)];
        var step = home.WithSource("source", "content").Step(
            new HomeFilesDeclaration([new HomeFile("source", "target", "managed")], linkDirectory: "bin", links: links));

        // Act
        var plan = await StepRun.Plan(step);
        var apply = await StepRun.Apply(step);

        // Assert
        plan.Reason.ShouldBe(
            $"bin/{name}: The link leads to {target}, and nothing that homeFiles declares or that exists is there. Install it first, or declare the link with mayBeMissing.");
        apply.Steps[0].Observed.Reason.ShouldBe(plan.Reason);
        home.PathOf("target").ShouldNotExistAsFile();
        new FileInfo(home.PathOf($"bin/{name}")).LinkTarget.ShouldBeNull();
    }

    [UnixTheory]
    [InlineData("directory/tool", true)]
    [InlineData("again/tool", true)]
    [InlineData("directory/missing", false)]
    public async Task A_link_can_lead_through_a_declared_link_to_a_directory(string target, bool isPresent)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("programs/tool", string.Empty);
        var step = home.Step(new HomeFilesDeclaration([], linkDirectory: "bin", links:
            [new HomeLink("directory", home.PathOf("programs")), new HomeLink("again", "directory"), new HomeLink("tool", target)]));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBe(isPresent, report.Steps[0].Observed.Reason ?? report.Failure() ?? string.Empty);
        File.Exists(home.PathOf("bin/tool")).ShouldBe(isPresent);
    }

    [UnixFact]
    public async Task An_installed_link_whose_target_went_away_stops_the_step()
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("bin"));
        File.CreateSymbolicLink(home.PathOf("bin/tool"), "/nonexistent/example/tool");
        var step = home.Step(new HomeFilesDeclaration([], linkDirectory: "bin", links: [new HomeLink("tool", "/nonexistent/example/tool")]));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldNotBeNull().ShouldStartWith("bin/tool: The link leads to /nonexistent/example/tool", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("/usr")]
    [InlineData("/bin/sh")]
    [InlineData("own")]
    [InlineData("directory")]
    [InlineData("share")]
    [InlineData("share/installed")]
    [InlineData("alias")]
    public async Task A_link_leads_to_what_exists_or_to_what_the_same_section_creates(string target)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("bin/own", string.Empty).WithSource("source", "content");
        Directory.CreateDirectory(home.PathOf("bin/directory"));
        var step = home.Step(new HomeFilesDeclaration(
            [new HomeFile("source", "bin/share/installed", "managed"), new HomeFile("source", "bin/other", "managed", alias: "alias")],
            linkDirectory: "bin", links: [new HomeLink("first", target), new HomeLink("second", "first")]));

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason ?? report.Failure());
        Path.Exists(home.PathOf("bin/second")).ShouldBeTrue();
        await StepRun.ShouldBeSatisfied(step);
    }

    [Fact]
    public async Task A_kind_of_the_host_makes_the_content_from_the_source_and_the_installed_file()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("source", "S").WithInstalled("target", "I");
        ComputedFileKind join = new(static context => new ReadOnlyMemory<byte>([.. context.Source.Span, .. context.Installed!.Value.Span]));
        var step = home.Step(new HomeFilesDeclaration([new HomeFile("source", "target", "join")]), new Dictionary<string, IHomeFileKind> { ["join"] = join });

        // Act
        _ = await StepRun.Apply(step);

        // Assert
        home.Installed("target").ShouldBe("SI");
    }

    [Fact]
    public async Task An_unknown_kind_blocks_the_step_and_names_the_known_ones()
    {
        // Arrange
        using HomeScenario home = new();
        var step = home.WithSource("source", "text").Step(new HomeFile("source", "target", "other"));

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason.ShouldBe("files[0].kind other is not known. The kinds are managed, private, create, template, merge-json, terminal-settings, json-settings, codex-settings, line, powershell-profile.");
    }

    [Theory]
    [InlineData("managed")]
    [InlineData("a b")]
    public void A_kind_of_the_host_needs_a_name_of_its_own(string name)
    {
        // Arrange
        using HomeScenario home = new();
        Dictionary<string, IHomeFileKind> kinds = new() { [name] = new ComputedFileKind(static context => context.Source) };
        Action create = () => home.Step(new HomeFilesDeclaration([]), kinds);

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith($"The kind {name} must have a name of its own", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("assets", "home")]
    [InlineData("/assets", "home")]
    public void Relative_directories_are_refused(string assets, string home)
    {
        // Arrange
        Action create = () => _ = new HomeFilesStep(new HomeFilesDeclaration([]), assets, home);

        // Act, Assert
        create.ShouldThrow<ArgumentException>().Message.ShouldContain("must be an absolute path", StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task On_windows_a_credential_helper_that_is_an_alias_below_the_home_directory_is_refused()
    {
        // Arrange
        using HomeScenario home = new();
        home.WithSource("credential", "[credential \"https://git.example.invalid\"]\n\thelper = !~/alias get\n").WithSource("tool", "example");
        HomeFilesDeclaration declaration = new(
            [new HomeFile("credential", "helper", "git-credential"), new HomeFile("tool", "installed", "managed", executable: true, alias: "alias")],
            git: new GitDeclaration(".example-recovery", credentials: [new GitCredentialDeclaration("https://git.example.invalid", "helper", "reset")]));

        // Act
        var observation = await StepRun.Plan(home.Step(declaration));

        // Assert
        observation.Reason.ShouldBe("helper: The source credential names a helper whose program is a file that is missing.");
        home.PathOf("helper").ShouldNotExistAsFile();
    }
}
