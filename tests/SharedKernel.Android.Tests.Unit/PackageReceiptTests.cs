using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests the receipt, the state directory and the package list.</summary>
[Trait(TestTraitNames.CapabilityName, "PackageChanges")]
public sealed class PackageReceiptTests : IDisposable
{
    private const string First = PackageScenario.First;

    private readonly PackageScenario _scenario = new();

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task The_state_belongs_to_the_owner_and_has_no_serial()
    {
        // Act
        _ = await _scenario.Apply(PackageAction.Disable, First);

        // Assert
        File.GetUnixFileMode(_scenario.State).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(_scenario.Receipt).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        var receipt = await File.ReadAllTextAsync(_scenario.Receipt, TestContext.Current.CancellationToken);
        receipt.ShouldNotContain(FakePhone.Hardware, StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_state_directory_that_others_can_use_is_refused()
    {
        // Arrange
        Directory.CreateDirectory(_scenario.State, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead);

        // Act
        var exception = await _scenario.Refuse(PackageAction.Disable, First);

        // Assert
        exception.Message.ShouldContain("mode 0700", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_receipt_that_others_can_read_is_refused()
    {
        // Arrange
        _ = await _scenario.Apply(PackageAction.Disable, First);
        File.SetUnixFileMode(_scenario.Receipt, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);

        // Act
        var exception = await _scenario.Refuse(PackageAction.Undo, First);

        // Assert
        exception.Message.ShouldContain("mode 0600", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"version\": 1", "\"version\": 2", "is invalid")]
    [InlineData("\"user\": 0", "\"user\": 10", "another phone or user")]
    [InlineData("\"disable\"", "\"other\"", "is invalid")]
    [InlineData("\"original\": 0", "\"original\": 3", "is invalid")]
    [InlineData("com.example.first", "first", "is invalid")]
    public async Task A_receipt_with_another_content_is_refused(string text, string replacement, string expected)
    {
        // Arrange
        _ = await _scenario.Apply(PackageAction.Disable, First);
        var receipt = await File.ReadAllTextAsync(_scenario.Receipt, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(_scenario.Receipt, receipt.Replace(text, replacement, StringComparison.Ordinal), TestContext.Current.CancellationToken);

        // Act
        var exception = await _scenario.Refuse(PackageAction.Undo, First);

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_second_run_is_refused()
    {
        // Arrange
        _ = await _scenario.Apply(PackageAction.Disable, First);
        await using FileStream held = new(Path.Combine(_scenario.State, "phone-packages.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        // Act
        Func<Task> act = async () => await _scenario.Preview(PackageAction.Undo, First);
        var exception = await act.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain("Another run", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "1 to 512")]
    [InlineData("# only a comment\n", "1 to 512")]
    [InlineData("com.example.one\nPRIVATE\n", "Line 2")]
    [InlineData("com.example.one\ncom.example.one\n", "Line 2")]
    [InlineData("com.example.one;PRIVATE", "Line 1")]
    [InlineData("com..example", "Line 1")]
    public void An_invalid_list_is_refused_by_line(string content, string expected)
    {
        // Act
        Func<object?> act = () => PackageList.Parse(Encoding.UTF8.GetBytes(content));
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
        exception.Message.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_that_is_not_text_or_too_large_is_refused()
    {
        // Act, Assert
        Func<object?> act = static () => PackageList.Parse([0xFF]);
        act.ShouldThrow<InvalidOperationException>();
        Func<object?> second = static () => PackageList.Parse(new byte[PackageList.MaxBytes + 1]);
        second.ShouldThrow<InvalidOperationException>();
    }

    [Theory]
    [InlineData("unknown", 0)]
    [InlineData("NULL", 0)]
    [InlineData(FakePhone.Hardware, -1)]
    public void A_placeholder_serial_or_a_negative_user_is_refused(string hardware, int user)
    {
        // Arrange
        PackageChangeRequest request = new()
        {
            Action = PackageAction.Remove,
            List = PackageList.Parse("com.example.one"u8),
            Serial = AdbSerial.Create(FakePhone.Transport).ShouldBeSuccess(),
            HardwareSerial = AdbSerial.Create(hardware).ShouldBeSuccess(),
            StateDirectory = _scenario.State,
            User = user,
        };

        // Act
        var exception = Record.Exception(() => new PackageChanges(_scenario.Phone.Client, request));

        // Assert
        exception.ShouldBeAssignableTo<ArgumentException>();
    }

    [SymbolicLinkTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_state_directory_itself_must_not_be_a_link(bool isFinal)
    {
        // Arrange
        var parent = Path.GetDirectoryName(_scenario.State)!;
        var home = Directory.CreateDirectory(Path.Combine(parent, "home")).FullName;
        var link = Path.Combine(parent, "linked");
        Directory.CreateSymbolicLink(link, home);

        // Act
        var exception = Record.Exception(() => new PackageReceipt(isFinal ? link : Path.Combine(link, "state"), FakePhone.Hardware, 0));

        // Assert
        var refusal = exception?.GetType();
        refusal.ShouldBe(isFinal ? typeof(InvalidOperationException) : null);
    }

    [Fact]
    public async Task A_replaced_file_leaves_no_temporary_file()
    {
        // Arrange
        OwnerOnly.CreateDirectory(_scenario.State);
        var path = Path.Combine(_scenario.State, "file");

        // Act
        await OwnerOnly.Replace(path, "first"u8.ToArray(), TestContext.Current.CancellationToken);
        await OwnerOnly.Replace(path, "second"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        Directory.GetFileSystemEntries(_scenario.State).ShouldHaveSingleItem().ShouldBe(path);
        var content = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        content.ShouldBe("second");
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
