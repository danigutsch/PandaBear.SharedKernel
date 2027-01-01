using static SharedKernel.Packages.Tool.Tests.Component.ApplyHarness;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests how <c>plan</c> and <c>apply</c> report the steps that prepare a host; nothing is installed.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class SetupCommandTests
{
    private const string Configuration =
        """{"version":1,"packages":{"npm":["example=1.2.3"]},"prerequisites":{"apt":["snapd"]},"mise":{"tools":[{"name":"node","version":"24"}]},"snapConnections":[{"snap":"tool","plug":"network"}]}""";

    [Fact]
    public async Task The_preview_lists_every_phase_in_order_with_its_privilege()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var installer = ScriptedProcessRunner.InOrder();

        // Act
        var (exitCode, output, error) = await Run(repository.Path, FreshHost(), installer);

        // Assert
        error.ShouldBe(string.Empty);
        output.ShouldBe("""
            prerequisites: install the apt package snapd (elevated)
            connections: connect tool:network (elevated)
            tools: select node@24 with mise (unprivileged)
            npm: install example=1.2.3 (unprivileged)
            Preview only. Pass --execute to install.

            """);
        exitCode.ShouldBe(1);
        installer.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Plan_reports_the_same_steps()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);

        // Act
        var (exitCode, output, error) = await PackagesToolHarness.Run(repository.Path, FreshHost(), PackagesToolHarness.ResolveAll);

        // Assert
        error.ShouldBe(string.Empty);
        output.ShouldBe("""
            prerequisites: install the apt package snapd
            connections: connect tool:network
            tools: select node@24 with mise
            npm: install example=1.2.3
            Setup steps pending: 3.
            1 of 1 declared packages need a change.

            """);
        exitCode.ShouldBe(1);
    }

    [Fact]
    public async Task Execute_without_elevation_runs_the_unprivileged_steps_and_reports_the_refused_ones()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var installer = ScriptedProcessRunner.Returning(new ProcessOutput(0, ""));

        // Act
        var (exitCode, output, _) = await Run(repository.Path, FreshHost(), installer, "--execute");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldStartWith("""
            prerequisites: install the apt package snapd: elevation denied; pass --allow-elevation
            connections: connect tool:network: elevation denied; pass --allow-elevation
            tools: select node@24 with mise: applied
            npm: install example=1.2.3: applied
            prerequisites: still needed: install the apt package snapd

            """, StringComparison.Ordinal);
        installer.Runs.Select(static run => run.FileName).ShouldBe(["/fake/mise", "/fake/npm"]);
    }

    [Fact]
    public async Task Execute_succeeds_when_the_second_read_finds_every_step_done()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository("""{"version":1,"packages":{},"prerequisites":{"apt":["example-tool"]}}""");
        var installed = "";
        var observer = ScriptedProcessRunner.Answering(_ => new ProcessOutput(0, installed));
        var installer = ScriptedProcessRunner.Answering(run =>
        {
            installed = run.Arguments.Contains("install") ? "example-tool\t1.0\tii \n" : installed;
            return new ProcessOutput(0, "Package: example-tool\n");
        });

        // Act
        var first = await Run(repository.Path, observer, installer, "--execute", "--allow-elevation");
        var runs = installer.Runs.Count;
        var second = await Run(repository.Path, observer, installer, "--execute", "--allow-elevation");

        // Assert
        first.ShouldBe((0, "prerequisites: install the apt package example-tool: applied\nAll 0 declared packages are installed.\n", string.Empty));
        second.ShouldBe((0, "All 0 declared packages are installed.\n", string.Empty));
        installer.Runs.Count.ShouldBe(runs, "The second run has nothing to do.");
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_phase_that_cannot_be_determined_is_an_error_and_the_others_are_still_listed(string command)
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(
            """{"version":1,"packages":{"npm":["example=1.2.3"]},"mise":{"tools":[{"name":"node","version":"24"}]}}""");

        // Act
        var (exitCode, output, error) = await PackagesToolHarness.RunWithArguments(
            repository.Path, FreshHost(), static name => name == "mise" ? null : "/fake/" + name, command);

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldStartWith("npm: install example=1.2.3", StringComparison.Ordinal);
        error.ShouldBe("tools: mise was not found on PATH; these tools await it: node@24.\n");
    }

    [Fact]
    public async Task A_failed_step_prints_its_reason_without_control_characters()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository("""{"version":1,"packages":{},"mise":{"tools":[{"name":"node","version":"24"}]}}""");
        var installer = ScriptedProcessRunner.Returning(new ProcessOutput(1, "", "synthetic\u001b[2J failure"));

        // Act
        var (exitCode, output, _) = await Run(repository.Path, FreshHost(), installer, "--execute");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldContain("tools: select node@24 with mise: failed: ", StringComparison.Ordinal);
        output.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_paths_without_a_home_directory_are_an_error_and_never_point_below_the_root()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(
            """{"version":1,"packages":{"cargo":["example=1.2.3"]},"installation":{"searchPaths":[".cargo/bin"]}}""");
        var observer = NothingInstalled();
        var host = new PackageHost(new ExecutableMap(PackagesToolHarness.ResolveAll), observer, ScriptedProcessRunner.InOrder(), homeDirectory: null);

        // Act
        var (exitCode, output, error) = await Run(repository.Path, host);

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldStartWith("cargo: install example=1.2.3", StringComparison.Ordinal);
        error.ShouldBe("tools: the home directory is unknown, so installation.searchPaths is not used.\n");
        observer.Runs.ShouldAllSatisfy(static run => run.StartInfo.Environment["PATH"].ShouldBe(Environment.GetEnvironmentVariable("PATH")));
    }

    [Fact]
    public async Task Pending_lines_print_no_control_characters()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(Configuration);
        var plan = await new PackageHost(new ExecutableMap(PackagesToolHarness.ResolveAll), FreshHost(), ScriptedProcessRunner.InOrder(), repository.Path)
            .Setup(await PackagesConfiguration.Read(IO.FilePaths.ResolveLinks(repository.Path), TestContext.Current.CancellationToken), repository.Path)
            .Plan(TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();

        // Act
        await PackageReportWriter.WritePending(plan, static (id, action, _) => $"{id}\u001b[2J{action}", output, TestContext.Current.CancellationToken);

        // Assert
        var written = output.ToString();
        written.ShouldNotContain("\u001b", StringComparison.Ordinal);
        written.ShouldContain("tools\\u001B[2Jselect node@24 with mise\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_download_uses_the_client_of_the_host()
    {
        // Arrange
        using var repository = PackagesToolHarness.CreateRepository(
            $$$"""{"version":1,"packages":{"apt":["tool=1.0"]},"downloads":{"apt":[{"name":"tool","version":"1.0","architecture":"amd64","url":"https://example.com/tool.deb","sha256":"{{{new string('0', 64)}}}"}]}}""");
        using var content = new StaticContentHandler("another package"u8.ToArray());
        var installer = ScriptedProcessRunner.Returning(new ProcessOutput(0, "amd64\n"));
        var host = new PackageHost(
            new ExecutableMap(PackagesToolHarness.ResolveAll), NothingInstalled(), installer, repository.Path, () => new HttpClient(content, disposeHandler: false));

        // Act
        var (exitCode, output, _) = await Run(repository.Path, host, "--execute", "--allow-elevation");

        // Assert
        exitCode.ShouldBe(2);
        output.ShouldContain("apt: install tool=1.0: failed: ", StringComparison.Ordinal);
        output.ShouldContain("does not match its pinned digest", StringComparison.Ordinal);
        installer.Runs.ShouldHaveSingleItem().FileName.ShouldBe("/usr/bin/dpkg");
    }
}
