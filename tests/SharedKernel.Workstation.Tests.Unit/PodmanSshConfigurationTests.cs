using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which SSH configuration could send Podman to another server than the declared and pinned one.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class PodmanSshConfigurationTests
{
    private const string Host = "server.example.invalid";
    private const string Other = "\n  HostName other.example.invalid\n";
    private const string Renamed = $" sets a HostName that can count for {Host}";
    private const string Unclear = " could be read by Podman in another way";
    private const string NotFollowed = " has an Include that cannot be followed";

    /// <summary>Gets whether the permissions of a file can keep this process from reading it.</summary>
    public static bool IsBoundByFileModes => !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess;

    [Theory]
    [InlineData($"Host {Host}{Other}")]
    [InlineData("HostName other.example.invalid\n")]
    [InlineData("Host work *.example.invalid\n  hostname=other.example.invalid\n")]
    [InlineData("Host SERVER.example.invalid\r\n\tHOSTNAME = other.example.invalid\r\n")]
    [InlineData($"Host {Host}?{Other}")]
    [InlineData($"Host \"{Host}\"{Other}")]
    [InlineData($"Host work\n  HostName work.example.invalid\nMatch all{Other}")]
    [InlineData("Host *\n  HostName %h\n")]
    [InlineData($"Host * !other.example.invalid{Other}")]
    public async Task Another_host_name_for_the_declared_host_blocks_the_step_before_podman_starts(string text)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Steps[0].Observed.Reason.ShouldStartWith(Path.GetFullPath(account.Home.PathOf(EngineClientScenario.Configuration)) + Renamed, StringComparison.Ordinal);
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("a # in a key", $"Host#x y{Other}", Renamed)]
    [InlineData("a tab after an exclusion", $"Host * !{Host}\t{Other}", Unclear)]
    [InlineData("a tab before an exclusion", $"Host *\t!{Host}{Other}", Unclear)]
    [InlineData("a form feed after an exclusion", $"Host * !{Host}\f{Other}", Unclear)]
    [InlineData("a vertical tab after an exclusion", $"Host * !{Host}\v{Other}", Unclear)]
    [InlineData("a wide space after an exclusion", $"Host * !{Host}\u00a0{Other}", Unclear)]
    [InlineData("a NUL after an exclusion", $"Host * !{Host}\0{Other}", Unclear)]
    [InlineData("a carriage return after an exclusion", $"Host * !{Host}\r\r{Other}", Unclear)]
    [InlineData("a carriage return before a key", "\rHostName other.example.invalid\n", Unclear)]
    [InlineData("a carriage return after a key", "HostName\rother.example.invalid\n", Unclear)]
    [InlineData("a carriage return that hides a Host", $"x y\rHost work{Other}", Unclear)]
    [InlineData("a carriage return at the end", "HostName other.example.invalid\r", Unclear)]
    [InlineData("a byte-order mark", $"\uFEFFHost work{Other}", Unclear)]
    [InlineData("a letter that becomes an ASCII one", "\u0130nclude fragment\n", Unclear)]
    [InlineData("a wide space before a key", $"\u00a0Host work{Other}", Unclear)]
    [InlineData("a form feed before a key", $"\fHost work{Other}", Renamed)]
    [InlineData("a NUL in a key", $"Host\0 work{Other}", Renamed)]
    [InlineData("a key in quotes", $"\"Host\" work{Other}", Renamed)]
    [InlineData("an empty key", $"=Host work{Other}", Renamed)]
    [InlineData("an exclusion in quotes", $"Host * \"!{Host}\"{Other}", Renamed)]
    [InlineData("an exclusion in a comment", $"Host * #!{Host}{Other}", Renamed)]
    [InlineData("an exclusion in another case", $"Host * !SERVER.example.invalid{Other}", Renamed)]
    [InlineData("the host in quotes", $"HostName \"{Host}\"\n", Renamed)]
    [InlineData("two equals signs", $"HostName == {Host}\n", Renamed)]
    [InlineData("an empty value", "HostName\n", Renamed)]
    [InlineData("a wide space after the host", $"HostName {Host}\u00a0\n", Renamed)]
    [InlineData("a comment without a space after another name", "HostName other#x\n", Renamed)]
    [InlineData("a comment after another name", "HostName other # x\n", Renamed)]
    [InlineData("another name after the host", $"Host *\n  HostName {Host}{Other}", Renamed)]
    [InlineData("the host in another case", "HostName SERVER.example.invalid\n", Renamed)]
    [InlineData("the host with a trailing dot", $"HostName {Host}.\n", Renamed)]
    [InlineData("no line end", "HostName other.example.invalid", Renamed)]
    [InlineData("a backslash that continues no line", "Host work \\\nHostName work\nHost *\nHostName other.example.invalid\n", Renamed)]
    [InlineData("an Include with a tab", "Include a\tb\n", Unclear)]
    [InlineData("an Include with a letter outside ASCII", "Include \u00e9\n", Unclear)]
    [InlineData("an Include below the home directory", "Include ~/fragment\n", NotFollowed)]
    [InlineData("an Include of another account", "Include ~other/fragment\n", NotFollowed)]
    [InlineData("an Include in quotes", "Include \"fragment\"\n", NotFollowed)]
    [InlineData("an Include with a token", "Include %d/fragment\n", NotFollowed)]
    [InlineData("an Include with a variable", "Include ${EXAMPLE}/fragment\n", NotFollowed)]
    [InlineData("an Include with a pattern in a directory", "Include *.d/fragment\n", NotFollowed)]
    [InlineData("an Include with a character class", "Include [ab]\n", NotFollowed)]
    [InlineData("an Include that leaves a directory", "Include work.d/../fragment\n", NotFollowed)]
    [InlineData("an Include of itself", "Include config\n", "The SSH configuration includes too many files")]
    public async Task A_text_that_podman_can_read_in_another_way_blocks_the_step(string name, string text, string refusal)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(refusal, StringComparison.Ordinal, name);
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_long_line_is_read_to_its_end()
    {
        // Arrange
        var patterns = string.Concat(Enumerable.Repeat("work ", 100_000));
        using var account = new EngineClientScenario().Configures($"Host {patterns}*{Other}");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(Renamed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_ipv6_address_as_host_name_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Knows(EngineClientScenario.Pin("[2001:db8::1]:2222")).Configures("HostName 2001:db8::1\n");

        // Act
        var observation = await StepRun.Plan(account.Step(EngineClientScenario.Declaration("2001:db8::1")));

        // Assert
        observation.Reason.ShouldContain(" sets a HostName that can count for 2001:db8::1", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData($"Host work{Other}")]
    [InlineData($"Host serverXexample.invalid{Other}")]
    [InlineData("Host *\n  User other\n  Port 22\n  IdentityFile ~/.ssh/other\n  # HostName other.example.invalid\n")]
    [InlineData($"# \u00e9\nHost {Host}\r\n\tHostName\t{Host} # the same\r\n")]
    [InlineData($"Host * !{Host}{Other}")]
    [InlineData($"Host !{Host} *{Other}")]
    [InlineData(" \t \n\t\n")]
    [InlineData($"Host work\n  User Host{Other}")]
    [InlineData($"Host work#*{Other}")]
    [InlineData("Host work\n  Include \"other\"\n")]
    [InlineData("Include missing missing.d/*.conf\n")]
    public async Task A_configuration_that_keeps_the_declared_host_does_not_matter(string text)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
    }

    [Theory]
    [InlineData("Include fragment\n", ".ssh/fragment")]
    [InlineData("Include  work  fragment \n", ".ssh/fragment")]
    [InlineData("Host *\n  Include work.d/*.conf\n", ".ssh/work.d/1.conf")]
    [InlineData("Include work.d/?\n", ".ssh/work.d/\U0001F600")]
    public async Task An_included_file_counts_as_part_of_the_configuration(string text, string included)
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(text);
        _ = account.Home.WithInstalled(included, "HostName other.example.invalid\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(Renamed, StringComparison.Ordinal);
    }

    [Fact(Skip = "The test needs an account that file permissions bind, so not root or Windows.", SkipUnless = nameof(IsBoundByFileModes))]
    [UnsupportedOSPlatform("windows")]
    public async Task An_included_file_that_cannot_be_read_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Configures("Include fragment\n");
        _ = account.Home.WithInstalled(".ssh/fragment", "User other\n", UnixFileMode.UserWrite);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(account.Home.PathOf(".ssh/fragment"), StringComparison.Ordinal);
        account.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_included_name_that_is_no_file_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Configures("Include work.d/*\n");
        _ = account.Home.WithInstalled(".ssh/work.d/directory/1.conf", string.Empty);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(NotFollowed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_include_below_a_directory_whose_name_is_a_pattern_is_not_followed()
    {
        // Arrange
        using EngineClientScenario account = new();
        _ = account.Home.WithInstalled("a[b]/.ssh/config", "Include fragment\n");
        Func<Task> check = async () => await PodmanSshConfiguration.RequireSameHost(
            account.Home.PathOf("a[b]"), account.Home.PathOf("system/etc/ssh/ssh_config"), Host, TestContext.Current.CancellationToken);

        // Act
        var exception = await check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(NotFollowed, StringComparison.Ordinal);
    }

    [WindowsFact]
    public async Task On_windows_a_path_without_a_drive_is_not_followed()
    {
        // Arrange
        using var account = new EngineClientScenario().Configures("Include /fragment\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(NotFollowed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_too_large_blocks_the_step()
    {
        // Arrange
        using var account = new EngineClientScenario().Configures(new string('#', (1024 * 1024) + 1));

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldEndWith("is larger than 1 MiB.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData($"Host *{Other}")]
    [InlineData($"Match all{Other}")]
    public async Task The_configuration_of_the_system_counts_too(string text)
    {
        // Arrange
        using EngineClientScenario account = new();
        _ = account.Home.WithInstalled("system/etc/ssh/ssh_config", text);

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldContain(Renamed, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("system/etc/ssh/ssh_config", "system/etc/ssh/extra", "system/etc/ssh/fragment")]
    [InlineData("system/etc/ssh/ssh_config", "tools/ssh", ".ssh/fragment")]
    [InlineData(".ssh/config", "system/etc/ssh/extra", "system/etc/ssh/fragment")]
    [InlineData(".ssh/config", "tools/ssh", ".ssh/fragment")]
    public async Task A_relative_include_starts_at_the_directory_of_the_file_that_has_it(string file, string included, string expected)
    {
        // Arrange
        using EngineClientScenario account = new();
        _ = account.Home
            .WithInstalled(file, $"Include {account.Home.PathOf(included)}\n")
            .WithInstalled(included, "Include fragment\n")
            .WithInstalled(expected, "HostName other.example.invalid\n");

        // Act
        var observation = await StepRun.Plan(account.Step());

        // Assert
        observation.Reason.ShouldStartWith(account.Home.PathOf(expected) + Renamed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_name_that_appears_after_the_plan_keeps_the_connection()
    {
        // Arrange
        using var account = new EngineClientScenario().With(uri: "ssh://example@old.example.invalid:22/run/user/1234/podman/podman.sock");
        account.AfterFirstList = () => account.Configures("HostName other.example.invalid\n");

        // Act
        var report = await StepRun.Apply(account.Step());

        // Assert
        report.Failure().ShouldContain(Renamed, StringComparison.Ordinal);
        account.Changes.ShouldBeEmpty();
    }
}
