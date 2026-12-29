namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Tests the output and the exit codes of the commands of the catalog.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupsCommands")]
public sealed class CatalogCommandTests
{
    [Fact]
    public async Task A_catalog_that_agrees_succeeds()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("passed   catalog  The catalog agrees with the declared backups.\n");
        harness.Runner.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_problem_is_listed_with_exit_code_1()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("/srv/notes");

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(
            "failed   linux/My notes  No backup of the platform has a root that holds the path.\n"
            + "failed   home  The proof kept.txt is in no backup entry of the platform linux.\n");
    }

    [Theory]
    [InlineData("C:\\Users\\example", "/home/dani", "$HOME/work", "/home/dani/work/data")]
    [InlineData("/root", "/home/dani", "$HOME/work", "/home/dani/work/data")]
    [InlineData("/root", "~", "/home/dani/.cache", "~/.cache/x")]
    [InlineData("/home/dani", "~", "$HOME/work", "~/work/data")]
    public async Task The_home_of_the_caller_does_not_change_the_result(string callerHome, string root, string exclude, string path)
    {
        // Arrange
        using BackupsHarness harness = new() { CallerHome = callerHome };
        harness.WriteExcludingSource(root, exclude, "/home/dani");
        harness.WriteCatalog(path);

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldStartWith($"failed   linux/My notes  The exclude {exclude} leaves it out of the backup.\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, "$HOME/work", "needs $.sources[0].home")]
    [InlineData("/home/dani", "[ab]", "excludes.txt line 1: The pattern must not have [")]
    public async Task A_missing_home_and_an_unsupported_pattern_are_refused_with_exit_code_2(string? home, string exclude, string message)
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteExcludingSource("/home/dani", exclude, home);
        harness.WriteCatalog("/home/dani/notes");

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ShouldFail(2, message);
    }

    [Fact]
    public async Task A_missing_catalog_is_refused_with_exit_code_2()
    {
        // Arrange
        using BackupsHarness harness = new();

        // Act
        var run = await harness.Run("catalog", "check");

        // Assert
        run.ShouldFail(2, ".config/sharedkernel-backup-catalog.json does not exist.");
    }

    [Fact]
    public async Task An_entry_is_printed()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "show", "linux", "My notes");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe("name: My notes\nplatform: linux\npath: ~/kept.txt\nsource: backup\nrecovery: restore it\n");
    }

    [Fact]
    public async Task The_inventory_of_standard_input_is_checked_without_its_content()
    {
        // Arrange
        using BackupsHarness harness = new() { Input = """{ "version": 1, "installed": { "android": ["org.example.secret"] } }""" };
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "check", "--inventory-stdin");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe("failed   inventory installed.android[0]  No entry of the catalog or the inventory has it in packages.\n");
        run.Error.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("check")]
    [InlineData("show", "linux", "My notes")]
    public async Task An_inventory_from_a_terminal_is_refused_with_exit_code_2(params string[] arguments)
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run(["catalog", .. arguments, "--inventory-stdin"]);

        // Assert
        run.ShouldFail(2, "--inventory-stdin reads a JSON document from standard input. Pipe it to the command.");
    }

    [Fact]
    public async Task A_name_of_the_inventory_is_printed_with_escaped_text()
    {
        // Arrange
        using BackupsHarness harness = new()
        {
            Input = """
                { "version": 1, "reinstallOnly": [{ "name": "App\u202E", "packages": { "android": ["org.example.app"] } }],
                  "seeding": [{ "name": "App\u202E", "source": "https://app.example.invalid/", "method": "server" }] }
                """,
        };
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "show", "android", "App\u202E", "--inventory-stdin");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldBe(
            "name: App\\u202E\nplatform: android\nrecovery: Reinstall the package. It has no settings to recover.\npackages.android: org.example.app\n"
            + "seeding.source: https://app.example.invalid/\nseeding.method: server\n");
    }

    [Fact]
    public async Task An_unknown_entry_is_refused_with_exit_code_2()
    {
        // Arrange
        using BackupsHarness harness = new();
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "show", "windows", "My notes");

        // Assert
        run.ShouldFail(2, "has no entry My notes for windows.");
    }

    [Fact]
    public async Task An_unknown_entry_with_an_inventory_is_missing_in_both()
    {
        // Arrange
        using BackupsHarness harness = new() { Input = """{ "version": 1 }""" };
        harness.WriteCatalog("~/kept.txt");

        // Act
        var run = await harness.Run("catalog", "show", "windows", "My notes", "--inventory-stdin");

        // Assert
        run.ShouldFail(2, "The catalog and the inventory have no entry My notes for windows.");
    }
}
