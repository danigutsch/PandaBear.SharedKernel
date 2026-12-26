using System.Net;
using SharedKernel.Android.Tests.Unit;

namespace SharedKernel.Android.Tool.Tests.Component;

/// <summary>Tests <c>packages</c>, <c>releases</c>, <c>inbox</c> and <c>qr</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "PhoneCommands")]
public sealed class PhoneCommandTests : IDisposable
{
    private const string Package = "com.example.first";
    private const string Unsupported = """{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }], "pins": {} }""";
    private const string Store = """{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/packages/org.example.app" }], "pins": {} }""";

    private static readonly string[] Packages = ["--list", "packages.list", "--state", "state", "--serial", FakePhone.Transport, "--device-id", FakePhone.Hardware];
    private static readonly string[] Inbox = ["--name", "feeds", "--secrets-root", "secrets", "--state", "state"];

    private readonly PhoneHarness _harness = new();

    [Theory]
    [InlineData("remove")]
    [InlineData("disable")]
    public async Task Packages_change_and_come_back(string action)
    {
        // Arrange
        _harness.Write("packages.list", Package);
        _harness.Phone.Packages.System[Package] = (true, 0);

        // Act
        var plan = await _harness.Run(["packages", action, "plan", .. Packages]);
        var apply = await _harness.Run(["packages", action, "apply", .. Packages]);
        var current = await _harness.Run(["packages", action, "plan", .. Packages]);
        var undo = await _harness.Run(["packages", "undo", "apply", .. Packages]);

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed);
        plan.Output.ShouldContain("Pending packages: 1.", StringComparison.Ordinal);
        apply.ShouldSucceed();
        current.ShouldSucceed();
        undo.ShouldSucceed();
        _harness.Phone.Packages.System[Package].ShouldBe((true, 0));
    }

    [Theory]
    [InlineData("--serial", "-e")]
    [InlineData("--device-id", "unknown")]
    [InlineData("--user", "-1")]
    public async Task An_unusable_phone_selection_is_refused(string option, string value)
    {
        // Arrange
        _harness.Write("packages.list", Package);
        string[] arguments = [.. Packages.Where((_, index) => index % 2 == 0 ? Packages[index] != option : Packages[index - 1] != option), option + "=" + value];

        // Act
        var run = await _harness.Run(["packages", "remove", "plan", .. arguments]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        _harness.Phone.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"packageName":"org.example.app","packages":[{"versionCode":7}]}""", ToolExitCodes.Success)]
    [InlineData(HttpStatusCode.OK, "{}", ToolExitCodes.Failed)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", ToolExitCodes.NoResult)]
    public async Task The_network_decides_the_exit_code(HttpStatusCode status, string body, int exitCode)
    {
        // Arrange
        using ReleaseServer server = new(status, body);
        _harness.Server = server;
        _harness.Input = Store;

        // Act
        var run = await _harness.Run("releases", "check", "--network", "--window", "5");

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Output.ShouldContain("Published releases verified:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_check_that_proves_nothing_has_no_result()
    {
        // Arrange
        _harness.Input = Unsupported;

        // Act
        var run = await _harness.Run("releases", "check");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Output.ShouldContain("Unsupported sources, not proven: 1.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_input_above_its_limit_is_refused()
    {
        // Arrange
        _harness.Input = new string(' ', QrCodeImages.MaxBytes + 1);

        // Act
        var run = await _harness.Run("qr", "plan", "--output", "codes");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "larger than its limit");
    }

    [Fact]
    public async Task An_empty_inbox_succeeds()
    {
        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", .. Inbox]);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("No export has arrived.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_export_is_encrypted_without_omitted_members()
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"accounts":["PRIVATE"],"feeds":[1]}""");

        // Act
        var plan = await _harness.Run(["inbox", "capture", "plan", .. Inbox]);
        var apply = await _harness.Run(["inbox", "capture", "apply", .. Inbox]);
        var current = await _harness.Run(["inbox", "capture", "plan", "--home", ".", .. Inbox]);

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed);
        apply.ShouldSucceed();
        current.ShouldSucceed();
        _harness.Sops.Plaintexts.ShouldHaveSingleItem().ShouldNotContain("PRIVATE", StringComparison.Ordinal);
        _harness.PathOf("secrets/phone/feeds.sops.json").ShouldExistAsFile();
    }

    [Fact]
    public async Task A_failed_encryption_has_no_result()
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":["PRIVATE"]}""");
        _harness.Sops.IsFailing = true;

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", .. Inbox]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "sops failed.");
        run.Error.ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Images_are_written_without_showing_their_address()
    {
        // Arrange
        _harness.Input = """{ "version": 1, "codes": [{ "name": "installer", "url": "https://phone.example.invalid/app.apk" }] }""";

        // Act
        var plan = await _harness.Run("qr", "plan", "--output", "codes");
        var apply = await _harness.Run("qr", "apply", "--output", "codes");
        var current = await _harness.Run("qr", "plan", "--output", "codes");

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed);
        apply.ShouldSucceed();
        current.ShouldSucceed();
        apply.Output.ShouldBe("Wrote qr-installer.svg\n");
        _harness.PathOf("codes/qr-installer.svg").ShouldExistAsFile();
    }

    /// <inheritdoc />
    public void Dispose() => _harness.Dispose();
}
