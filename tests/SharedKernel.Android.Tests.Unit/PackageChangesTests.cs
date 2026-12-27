namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests how packages are removed, disabled and restored.</summary>
[Trait(TestTraitNames.CapabilityName, "PackageChanges")]
public sealed class PackageChangesTests : IDisposable
{
    private const string First = PackageScenario.First;
    private const string Second = PackageScenario.Second;
    private const string Third = PackageScenario.Third;

    private readonly PackageScenario _scenario = new();

    [Fact]
    public async Task A_preview_changes_nothing_and_names_lines_only()
    {
        // Act
        var pending = await _scenario.Preview(PackageAction.Remove, First, Second);

        // Assert
        pending.ShouldBe(2);
        _scenario.Packages.Changes.ShouldBeEmpty();
        _scenario.State.ShouldNotExistAsDirectory();
        _scenario.Output.ShouldContain("Line 2: remove for Android user 0.", StringComparison.Ordinal);
        _scenario.Output.ShouldContain("can delete the data", StringComparison.Ordinal);
        _scenario.Output.ShouldNotContain("com.example", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removed_packages_come_back_with_their_original_state()
    {
        // Act
        _ = await _scenario.Apply(PackageAction.Remove, First, Second);
        var again = await _scenario.Preview(PackageAction.Remove, First, Second);
        var undone = await _scenario.Apply(PackageAction.Undo, First, Second);

        // Assert
        again.ShouldBe(0);
        undone.ShouldBe(2);
        _scenario.Packages.System[First].ShouldBe((true, 0));
        _scenario.Packages.System[Second].ShouldBe((true, 1));
    }

    [Fact]
    public async Task Disabled_packages_come_back_with_their_original_state()
    {
        // Act
        _ = await _scenario.Apply(PackageAction.Disable, First, Second);
        var disabled = _scenario.Packages.System[First];
        _ = await _scenario.Apply(PackageAction.Undo, First, Second);

        // Assert
        disabled.ShouldBe((true, 3));
        _scenario.Packages.System[First].ShouldBe((true, 0));
        _scenario.Packages.System[Second].ShouldBe((true, 1));
    }

    [Fact]
    public async Task A_protected_package_is_disabled_instead()
    {
        // Arrange
        _scenario.Packages.Protected.Add(First);

        // Act
        _ = await _scenario.Apply(PackageAction.Remove, First);

        // Assert
        _scenario.Packages.System[First].ShouldBe((true, 3));
        var receipt = await File.ReadAllTextAsync(_scenario.Receipt, TestContext.Current.CancellationToken);
        receipt.ShouldContain("\"disable\"", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_package_that_was_already_absent_is_not_brought_back()
    {
        // Arrange
        _scenario.Packages.System[First] = (false, 0);
        _ = await _scenario.Apply(PackageAction.Remove, First, Second);

        // Act
        var undone = await _scenario.Apply(PackageAction.Undo, First, Second);

        // Assert
        undone.ShouldBe(1);
        _scenario.Packages.System[First].IsInstalled.ShouldBeFalse();
    }

    [Fact]
    public async Task A_lost_answer_keeps_the_undo_entry()
    {
        // Arrange
        _scenario.Packages.LostAnswers = 1;

        // Act
        var exception = await _scenario.Refuse(PackageAction.Remove, First);
        _ = await _scenario.Apply(PackageAction.Undo, First);

        // Assert
        exception.Message.ShouldContain("Stopped at line 2", StringComparison.Ordinal);
        _scenario.Packages.System[First].ShouldBe((true, 0));
    }

    [Fact]
    public async Task A_refusal_that_changed_nothing_leaves_no_undo_entry()
    {
        // Arrange
        _scenario.Packages.RefusesChanges = true;

        // Act
        var exception = await _scenario.Refuse(PackageAction.Remove, First);
        _scenario.Packages.RefusesChanges = false;
        var undo = await _scenario.Preview(PackageAction.Undo, Second);

        // Assert
        exception.Message.ShouldNotContain("REFUSED", StringComparison.Ordinal);
        undo.ShouldBe(0);
    }

    [Fact]
    public async Task An_interrupted_undo_continues()
    {
        // Arrange
        _ = await _scenario.Apply(PackageAction.Remove, Second);
        _scenario.Packages.LostAnswers = 1;
        _ = await _scenario.Refuse(PackageAction.Undo, Second);

        // Act
        _ = await _scenario.Apply(PackageAction.Undo, Second);

        // Assert
        _scenario.Packages.System[Second].ShouldBe((true, 1));
    }

    [Fact]
    public async Task An_undo_needs_every_changed_package()
    {
        // Arrange
        _ = await _scenario.Apply(PackageAction.Remove, First, Second);

        // Act
        var exception = await _scenario.Refuse(PackageAction.Undo, First);

        // Assert
        exception.Message.ShouldContain("Use the original list", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_package_that_someone_else_changed_is_refused()
    {
        // Arrange
        _ = await _scenario.Apply(PackageAction.Disable, First);
        _scenario.Packages.System[First] = (true, 1);

        // Act
        var exception = await _scenario.Refuse(PackageAction.Undo, First);

        // Assert
        exception.Message.ShouldContain("not in the state that the receipt describes", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_package_of_the_user_is_refused_before_anything_changes()
    {
        // Arrange
        _scenario.Packages.Installed.Add("com.example.own");

        // Act
        var exception = await _scenario.Refuse(PackageAction.Remove, First, "com.example.own");

        // Assert
        exception.Message.ShouldContain("line 3", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("com.example", StringComparison.Ordinal);
        _scenario.Packages.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Packages:\n  Package [com.example.first] (1):\n    User 0: installed=true\n")]
    [InlineData("Packages:\n  Package [com.example.first] (1):\n    User 0: installed=true enabled=5\n")]
    [InlineData("Packages:\n  Package [com.example.first] (1):\n    User 0: installed=true enabled=2\n")]
    [InlineData("Hidden system packages:\n  Package [com.example.first] (1):\n    User 0: installed=true enabled=0\n")]
    public async Task An_unclear_state_is_refused(string dump)
    {
        // Arrange
        _scenario.Packages.Dump = dump;

        // Act, Assert
        _ = await _scenario.Refuse(PackageAction.Remove, First);
        _scenario.Packages.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_phone_that_replaced_the_selected_one_is_not_changed()
    {
        // Arrange
        _scenario.Packages.Hardware = "fixture-other-hardware";

        // Act
        var exception = await _scenario.Refuse(PackageAction.Remove, First);

        // Assert
        exception.Message.ShouldContain("Another phone answers now", StringComparison.Ordinal);
        _scenario.Packages.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_phone_with_another_hardware_serial_is_refused()
    {
        // Arrange
        _scenario.Phone.OtherHardware[FakePhone.Transport] = "fixture-other-hardware";

        // Act
        var exception = await _scenario.Refuse(PackageAction.Remove, First);

        // Assert
        exception.Message.ShouldContain("another hardware serial", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("fixture", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Names_and_serials_reach_the_phone_on_standard_input_only()
    {
        // Act
        _ = await _scenario.Apply(PackageAction.Remove, First, Second, Third);

        // Assert
        _scenario.Phone.Calls.ShouldNotContain(static call => call.Any(static argument =>
            argument.Contains("com.example", StringComparison.Ordinal) || argument.Contains(FakePhone.Hardware, StringComparison.Ordinal)));
    }

    [LinuxFact]
    public async Task The_guard_stops_a_real_shell_before_the_command()
    {
        // Arrange
        var device = await _scenario.Phone.Open();
        // WHY: The colon is a command that does nothing. It keeps the fake package manager from answering in place of the shell.
        const string guarded = ":\n" + UserPackages.Guard + "\necho \"$package\"";

        // Act
        var same = await device.Run(guarded, "fixture-hardware\ncom.example.first\n"u8.ToArray(), 100, TestContext.Current.CancellationToken);
        var other = await device.Run(guarded, "fixture-other\ncom.example.first\n"u8.ToArray(), 100, TestContext.Current.CancellationToken);

        // Assert
        same.ShouldBe(new AdbShellOutput(0, "com.example.first\n", string.Empty));
        other.ExitCode.ShouldBe(75);
        other.Output.ShouldBe(string.Empty);
    }

    [LinuxFact]
    public async Task The_guard_of_a_required_phone_stops_a_real_shell_before_the_script()
    {
        // Arrange
        var device = await _scenario.Phone.Open();
        const string script = "IFS= read -r data; echo \"$data\"";
        var same = device.Require(AdbSerial.Create(FakePhone.Hardware).ShouldBeSuccess());
        var other = device.Require(AdbSerial.Create("fixture-other").ShouldBeSuccess());

        // Act
        var output = await same.Run(script, "content\n"u8.ToArray(), 100, TestContext.Current.CancellationToken);
        Func<Task> act = async () => _ = await other.Run(script, "content\n"u8.ToArray(), 100, TestContext.Current.CancellationToken);

        // Assert
        output.ShouldBe(new AdbShellOutput(0, "content\n", string.Empty));
        await act.ShouldThrow<InvalidOperationException>();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
