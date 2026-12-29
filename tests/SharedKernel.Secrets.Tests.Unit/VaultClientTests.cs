namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests how <see cref="VaultClient"/> reads items and what it refuses.</summary>
[Trait(TestTraitNames.CapabilityName, "VaultClient")]
public sealed class VaultClientTests
{
    private const string Item = "files (desk)";
    private const string Note = "disposable-note-51c2";
    private readonly FakeVault _vault = new() { Items = { (Item, Note), ("files (desk) old", "other") } };

    [Fact]
    public async Task The_note_of_the_item_with_the_exact_name_is_returned_and_the_output_is_overwritten()
    {
        // Act
        using var note = await _vault.Client().ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Assert
        note.RevealUtf8().ShouldBe(Note + "\n");
        _vault.Commands.ShouldBe(["unlocked", "list --fields id,name", $"get --field notes -- {FakeVault.Id(0)}"]);
        _vault.Returned.ShouldHaveSingleItem().IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task The_whole_item_is_the_JSON_text_of_the_program()
    {
        // Act
        using var item = await _vault.Client().ReadItem(Item, wholeItem: true, TestContext.Current.CancellationToken);

        // Assert
        item.RevealUtf8().ShouldBe($$"""{ "data": { "password": "{{Note}}" } }""");
        _vault.Commands[^1].ShouldBe($"get --raw -- {FakeVault.Id(0)}");
    }

    [LinuxFact]
    public async Task The_program_starts_by_its_path_and_gets_only_the_variables_that_lead_to_its_agent()
    {
        // Arrange
        using EnvironmentVariableScope runtime = new("XDG_RUNTIME_DIR", "/run/user/1000");
        using EnvironmentVariableScope temporary = new("TMPDIR", null);
        using EnvironmentVariableScope agent = new("RBW_AGENT", "/tmp/agent");
        using EnvironmentVariableScope display = new("DISPLAY", ":0");

        // Act
        using var note = await _vault.Client().ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Assert
        _vault.Runs.ShouldAllSatisfy(static run =>
        {
            run.Executable.ShouldBe(FakeVault.Program);
            run.Environment.OrderBy(static variable => variable.Key, StringComparer.Ordinal).Select(static variable => $"{variable.Key}={variable.Value}").ShouldBe(
                ["HOME=/home/example", "PATH=/home/example/.cargo/bin:/usr/local/bin:/usr/bin:/bin", "XDG_RUNTIME_DIR=/run/user/1000"]);
        });
    }

    [LinuxTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_locked_vault_is_told_apart_and_gets_no_other_command(bool isWindows)
    {
        // Arrange
        _vault.IsLocked = true;
        Func<Task> read = async () => _ = await _vault.Client(isWindows).ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<VaultLockedException>();

        // Assert
        exception.Message.ShouldContain("rbw unlock", StringComparison.Ordinal);
        _vault.Commands.ShouldBe(["unlocked"]);
    }

    [Fact]
    public async Task A_vault_that_locks_itself_between_two_items_is_not_asked_again()
    {
        // Arrange
        _vault.ReadsUntilLocked = 1;
        var client = _vault.Client();
        using var first = await client.ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);
        Func<Task> read = async () => _ = await client.ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        _ = await read.ShouldThrow<VaultLockedException>();

        // Assert
        _vault.Commands.Count(static command => command.StartsWith("get", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Theory]
    [InlineData("files", "The vault has 0 items with the exact name \"files\", and exactly one is needed.")]
    [InlineData("twice", "The vault has 2 items with the exact name \"twice\", and exactly one is needed.")]
    [InlineData("empty", "The vault returned nothing for the item \"empty\".")]
    public async Task An_item_that_is_missing_ambiguous_or_empty_is_refused(string name, string message)
    {
        // Arrange
        _vault.Items.AddRange([("twice", Note), ("twice", Note), ("empty", " ")]);
        Func<Task> read = async () => _ = await _vault.Client().ReadItem(name, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("list --fields id,name", "The vault program did not list the names of the items.")]
    [InlineData("get --field notes -- 00000001-0000-0000-0000-000000000000", "The vault returned nothing for the item \"files (desk)\".")]
    public async Task A_command_that_fails_is_refused_without_its_output(string command, string message)
    {
        // Arrange
        _vault.Answers[command] = (1, $"{Item}\n{Note}");
        Func<Task> read = async () => _ = await _vault.Client().ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
    }

    [Theory]
    [InlineData("https://example.invalid/")]
    [InlineData("00000002-0000-0000-0000-000000000000")]
    public async Task A_name_that_the_program_reads_as_an_address_or_an_ID_returns_the_item_with_that_name(string name)
    {
        // Arrange
        _vault.Items.Add((name, "named"));

        // Act
        using var note = await _vault.Client().ReadItem(name, wholeItem: false, TestContext.Current.CancellationToken);

        // Assert
        note.RevealUtf8().ShouldBe("named\n");
        _vault.Commands[^1].ShouldBe($"get --field notes -- {FakeVault.Id(2)}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a\"b")]
    [InlineData("a'b")]
    [InlineData("a\\b")]
    [InlineData("a\nb")]
    public async Task A_name_that_a_command_line_can_change_is_refused_before_any_program_runs(string name)
    {
        // Arrange
        Func<Task> read = async () => _ = await _vault.Client().ReadItem(name, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        _ = await read.ShouldThrow<ArgumentException>();

        // Assert
        _vault.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_program_of_a_distribution_runs_without_a_shell_and_without_handed_over_variables()
    {
        // Arrange
        using EnvironmentVariableScope variable = new("WSLENV", "RBW_PROFILE/u");

        // Act
        using var note = await _vault.Client(isWindows: true).ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Assert
        string[] program = ["/usr/bin/env", "-u", "DISPLAY", "-u", "WAYLAND_DISPLAY", "-u", "DBUS_SESSION_BUS_ADDRESS", "-u", "RBW_TTY", "PATH=/home/example/.cargo/bin:/usr/local/bin:/usr/bin:/bin", FakeVault.Program];
        _vault.Runs.Select(static run => run.Arguments.Skip(3)).ShouldBe(
        [
            ["/usr/bin/id", "-u"],
            ["/usr/bin/printenv", "HOME"],
            [.. program, "unlocked"],
            [.. program, "list", "--fields", "id,name"],
            [.. program, "get", "--field", "notes", "--", FakeVault.Id(0)],
        ]);
        _vault.Runs.ShouldAllSatisfy(static run =>
        {
            run.Executable.ShouldBe(Path.Join(FakeVault.SystemDirectory, "wsl.exe"));
            run.Arguments.Take(3).ShouldBe(["--distribution", "Example", "--exec"]);
            run.Environment.ContainsKey("WSLENV").ShouldBeFalse();
        });
    }

    [Theory]
    [InlineData("/usr/bin/id -u", 1, "", "The WSL distribution of the vault cannot be used.")]
    [InlineData("/usr/bin/id -u", 0, "0", "must be an account other than root")]
    [InlineData("/usr/bin/printenv HOME", 0, "/", "is not a usable path")]
    [InlineData("/usr/bin/printenv HOME", 0, "/home/a:/tmp", "is not a usable path")]
    [InlineData("unlocked", 127, "", "The declared vault program cannot start.")]
    public async Task A_distribution_that_cannot_serve_the_vault_is_refused(string command, int exitCode, string text, string message)
    {
        // Arrange
        _vault.Answers[command] = (exitCode, text);
        Func<Task> read = async () => _ = await _vault.Client(isWindows: true).ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldNotBeOfType<VaultLockedException>();
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, null, "Windows needs distribution")]
    [InlineData(false, "Example", "distribution applies only on Windows.")]
    public async Task A_distribution_is_needed_on_one_system_only(bool isWindows, string? distribution, string message)
    {
        // Arrange
        VaultClient client = new(new VaultConfiguration(1, "~/.cargo/bin/rbw", distribution), "/home/example", isWindows ? FakeVault.SystemDirectory : null, _vault);
        Func<Task> read = async () => _ = await client.ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
        _vault.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_program_that_does_not_answer_in_time_is_refused()
    {
        // Arrange
        _vault.IsLate = true;
        Func<Task> read = async () => _ = await _vault.Client().ReadItem(Item, wholeItem: false, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The vault program did not answer in time.");
    }
}
