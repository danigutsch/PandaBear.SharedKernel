using System.Net;
using System.Text.Json.Nodes;
using SharedKernel.Android.Tests.Unit;
using SharedKernel.Secrets.Tests.Unit;

namespace SharedKernel.Android.Tool.Tests.Component;

/// <summary>Tests <c>packages</c>, <c>releases</c>, <c>inbox</c> and <c>qr</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "PhoneCommands")]
public sealed class PhoneCommandTests : IDisposable
{
    private const string Package = "com.example.first";
    private const string Unsupported = """{ "version": 1, "apps": [{ "name": "a", "source": "https://example.invalid/a" }], "pins": {} }""";
    private const string Store = """{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/packages/org.example.app" }], "pins": {} }""";

    private const string Two = """{ "version": 1, "apps": [{ "name": "a", "source": "https://f-droid.org/packages/org.example.app" }, { "name": "b", "source": "https://f-droid.org/packages/org.example.down" }], "pins": {} }""";

    private static readonly string[] Packages = ["--list", "packages.list", "--state", "state", "--serial", FakePhone.Transport, "--device-id", FakePhone.Hardware];
    private static readonly string[] Inbox = ["--name", "feeds", "--secrets-root", "secrets", "--state", "state"];
    private static readonly string[] InboxApply = [.. Inbox, "--rules-from-secrets-root"];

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
        var apply = await _harness.Run(["packages", action, "apply", "--force", .. Packages]);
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
        var run = await _harness.Run(["inbox", "capture", "apply", .. InboxApply]);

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
        var apply = await _harness.Run(["inbox", "capture", "apply", .. InboxApply]);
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
        var run = await _harness.Run(["inbox", "capture", "apply", .. InboxApply]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "sops could not encrypt the content");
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

    [Theory]
    [InlineData("remove")]
    [InlineData("disable")]
    public async Task A_package_change_needs_force(string action)
    {
        // Arrange
        _harness.Write("packages.list", Package);
        _harness.Phone.Packages.System[Package] = (true, 0);

        // Act
        var run = await _harness.Run(["packages", action, "apply", .. Packages]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Output.ShouldContain($"Line 1: {action}", StringComparison.Ordinal);
        run.Output.ShouldContain("Run again with --force", StringComparison.Ordinal);
        _harness.Phone.Packages.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("com.android.shell")]
    [InlineData("com.android.systemui")]
    [InlineData("com.android.providers.settings")]
    [InlineData("android")]
    [InlineData("com.android.packageinstaller")]
    [InlineData("com.google.android.packageinstaller")]
    [InlineData("com.android.permissioncontroller")]
    [InlineData("com.google.android.permissioncontroller")]
    [InlineData("com.android.settings")]
    [InlineData("com.android.phone")]
    [InlineData("com.android.providers.telephony")]
    [InlineData("com.android.providers.media")]
    [InlineData("com.android.providers.media.module")]
    [InlineData("com.example.kept")]
    public async Task A_protected_package_is_refused_before_any_change(string name)
    {
        // Arrange
        _harness.Configure(static configuration => configuration["packages"] = new JsonObject { ["protected"] = new JsonArray("com.example.kept") });
        _harness.Write("packages.list", $"{Package}\n{name}\n");
        _harness.Phone.Packages.System[Package] = (true, 0);
        _harness.Phone.Packages.System[name] = (true, 0);

        // Act
        var run = await _harness.Run(["packages", "disable", "apply", "--force", .. Packages]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Line 2 of the package list");
        run.Error.ShouldContain("protected", StringComparison.Ordinal);
        run.Error.ShouldNotContain(name, StringComparison.Ordinal);
        _harness.Phone.Packages.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(ToolExitCodes.NoResult)]
    [InlineData(ToolExitCodes.Success, "--allow-unproven")]
    public async Task A_source_without_an_answer_needs_permission(int exitCode, params string[] options)
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, """{"packageName":"org.example.app","packages":[{"versionCode":7}]}""") { Outage = "org.example.down" };
        _harness.Server = server;
        _harness.Input = Two;

        // Act
        var run = await _harness.Run(["releases", "check", "--network", .. options]);

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Output.ShouldContain("Published releases verified: 1, failures: 0, not reachable and not proven: 1.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ToolExitCodes.NoResult)]
    [InlineData(ToolExitCodes.Failed, "--allow-unproven")]
    public async Task An_unproven_source_counts_more_than_a_failure(int exitCode, params string[] options)
    {
        // Arrange
        using ReleaseServer server = new(HttpStatusCode.OK, "{}") { Outage = "org.example.down" };
        _harness.Server = server;
        _harness.Input = Two;

        // Act
        var run = await _harness.Run(["releases", "check", "--network", .. options]);

        // Assert
        run.ExitCode.ShouldBe(exitCode);
    }

    [Fact]
    public async Task Permission_for_unproven_sources_does_not_make_an_empty_check_pass()
    {
        // Arrange
        _harness.Input = Two;

        // Act
        var run = await _harness.Run("releases", "check", "--network", "--allow-unproven");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_captured_export_is_deleted_only_on_request(bool isDeleted)
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":[1]}""");
        string[] options = isDeleted ? ["--delete-captured"] : [];

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", .. InboxApply, .. options]);

        // Assert
        run.ShouldSucceed();
        File.Exists(_harness.PathOf("sync/feeds-1.json")).ShouldBe(!isDeleted);
    }

    [Fact]
    public async Task An_unchanged_export_is_deleted_too()
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":[1]}""");
        _ = await _harness.Run(["inbox", "capture", "apply", .. InboxApply]);

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", "--delete-captured", .. InboxApply]);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("is current", StringComparison.Ordinal);
        _harness.PathOf("sync/feeds-1.json").ShouldNotExistAsFile();
    }

    [Fact]
    public async Task A_failed_capture_keeps_the_export()
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":[1]}""");
        _harness.Sops.IsFailing = true;

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", "--delete-captured", .. InboxApply]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        _harness.PathOf("sync/feeds-1.json").ShouldExistAsFile();
    }

    [Fact]
    public async Task An_export_that_changed_during_the_capture_is_kept()
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":[1]}""");
        _harness.Sops.Meanwhile = () => _harness.Write("sync/feeds-1.json", """{"feeds":[1,2]}""");

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", "--delete-captured", .. InboxApply]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "changed");
        _harness.PathOf("sync/feeds-1.json").ShouldExistAsFile();
    }

    [Fact]
    public async Task A_plan_cannot_delete_an_export()
    {
        // Act
        var run = await _harness.Run(["inbox", "capture", "plan", "--delete-captured", .. Inbox]);

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "--delete-captured");
    }

    [Theory]
    [InlineData]
    [InlineData("--rules-root", "trusted", "--rules-from-secrets-root")]
    public async Task A_capture_needs_one_source_of_its_rules(params string[] rules)
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":[1]}""");

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", .. Inbox, .. rules]);

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "--rules-from-secrets-root");
        _harness.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_recipient_that_only_the_secrets_root_names_gets_nothing()
    {
        // Arrange
        _harness.Write("sync/feeds-1.json", """{"feeds":[1]}""");
        _harness.Write("trusted/.config/sharedkernel-secrets.json", PhoneHarness.Rules(TestRecipients.First, TestRecipients.Second));
        _harness.Write("secrets/.config/sharedkernel-secrets.json", PhoneHarness.Rules(TestRecipients.First, TestRecipients.Third));

        // Act
        var run = await _harness.Run(["inbox", "capture", "apply", "--rules-root", "trusted", .. Inbox]);

        // Assert
        run.ShouldSucceed();
        var document = await File.ReadAllTextAsync(_harness.PathOf("secrets/phone/feeds.sops.json"), TestContext.Current.CancellationToken);
        document.ShouldContain(TestRecipients.Second, StringComparison.Ordinal);
        document.ShouldNotContain(TestRecipients.Third, StringComparison.Ordinal);
    }

    [Fact]
    public void The_client_for_release_metadata_follows_no_redirect_and_keeps_no_cookie()
    {
        // Act
        using var handler = PhoneCommandLine.CreateHandler();

        // Assert
        handler.AllowAutoRedirect.ShouldBeFalse();
        handler.UseCookies.ShouldBeFalse();
        handler.Credentials.ShouldBeNull();
    }

    [Theory]
    [InlineData("[]", ToolExitCodes.NoResult)]
    [InlineData("[\"b\"]", ToolExitCodes.Success)]
    public async Task An_unsupported_source_needs_an_acknowledgement(string acknowledged, int exitCode)
    {
        // Arrange
        const string release = """{"tag_name":"v2","name":"App","draft":false,"prerelease":false,"assets":[{"name":"app.apk"}]}""";
        _harness.Input = $$"""{ "version": 1, "acknowledgedUnsupported": {{acknowledged}}, "apps": [{ "name": "a", "source": "https://github.com/example/app" }, { "name": "b", "source": "https://example.invalid/b" }], "pins": { "a": { "tag": "^v2$", "asset": "app\\.apk", "want": ["v2"], "reject": [], "releases": [{{release}}] } } }""";

        // Act
        var run = await _harness.Run("releases", "check");

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Output.ShouldContain("failures: 0", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_overridden_source_type_needs_an_acknowledgement()
    {
        // Arrange
        _harness.Input = """{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app", "obtainium": { "overrideSource": "HTML" } }], "pins": {} }""";

        // Act
        var run = await _harness.Run("releases", "check");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Output.ShouldContain("Unsupported sources, not proven: 1. Not acknowledged in the policy: 1.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unacknowledged_source_counts_more_than_a_failure()
    {
        // Arrange
        _harness.Input = """{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app" }, { "name": "b", "source": "https://example.invalid/b" }], "pins": { "a": { "tag": "^v2$", "asset": "app\\.apk", "want": ["v2"], "reject": [], "releases": [] } } }""";

        // Act
        var run = await _harness.Run("releases", "check");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Output.ShouldContain("failures: 1. Unsupported sources, not proven: 1. Not acknowledged in the policy: 1.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_app_without_the_network_is_reported_and_does_not_change_the_exit_code()
    {
        // Arrange
        const string release = """{"tag_name":"v2","name":"App","draft":false,"prerelease":false,"assets":[{"name":"app.apk"}]}""";
        _harness.Input = $$"""{ "version": 1, "apps": [{ "name": "a", "source": "https://github.com/example/app" }, { "name": "b", "source": "https://f-droid.org/packages/org.example.app" }], "pins": { "a": { "tag": "^v2$", "asset": "app\\.apk", "want": ["v2"], "reject": [], "releases": [{{release}}] } } }""";

        // Act
        var run = await _harness.Run("releases", "check");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("not judged: 1 (Source 2).", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Permission_for_unproven_sources_needs_the_network()
    {
        // Act
        var run = await _harness.Run("releases", "check", "--allow-unproven");

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "--allow-unproven needs --network.");
    }

    [Theory]
    [InlineData("--rules-root", "", "inbox capture apply --name feeds --secrets-root secrets --state state --rules-root ?")]
    [InlineData("--secrets-root", "", "inbox capture apply --name feeds --secrets-root ? --state state --rules-root secrets")]
    [InlineData("--state", "", "inbox capture apply --name feeds --secrets-root secrets --state ? --rules-root secrets")]
    [InlineData("--home", "", "inbox capture apply --name feeds --secrets-root secrets --state state --rules-root secrets --home ?")]
    [InlineData("--output", "", "qr plan --output ?")]
    [InlineData("--output", " ", "qr apply -o ?")]
    public async Task An_empty_directory_does_not_parse(string option, string value, string command)
    {
        // Act
        var run = await _harness.RunWith(value, command);

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, option + " requires a directory path.");
        _harness.Sops.Plaintexts.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("--adb", "", "packages disable plan --list packages.list --state state --serial fixture-usb --device-id fixture-hardware --adb ?")]
    [InlineData("--adb", "", "obtainium deliver plan --reviewed import.json --serial fixture-usb --kind import --declaration apps.json --export export.json --adb ?")]
    [InlineData("--adb", " ", "obtainium capture plan --secrets-root secrets --state state --adb ?")]
    [InlineData("--list", "", "packages remove apply --state state --serial fixture-usb --device-id fixture-hardware --list ?")]
    [InlineData("--reviewed", "", "obtainium deliver apply --serial fixture-usb --kind import --declaration apps.json --export export.json --reviewed ?")]
    [InlineData("--declaration", "", "obtainium render plan --kind import --output import.json --export export.json --declaration ?")]
    [InlineData("--export", "", "obtainium render apply --kind import --output import.json --declaration apps.json --export ?")]
    [InlineData("--export", " ", "obtainium deliver plan --reviewed import.json --serial fixture-usb --kind import --declaration apps.json --export ?")]
    [InlineData("--identity", "", "obtainium render apply --kind import --output import.json --secrets-root secrets --identity ?")]
    [InlineData("--output", "", "obtainium render apply --kind import --declaration apps.json --export export.json --output ?")]
    [InlineData("--output", " ", "obtainium render plan --kind import --declaration apps.json --export export.json -o ?")]
    public async Task An_empty_file_does_not_parse(string option, string value, string command)
    {
        // Act
        var run = await _harness.RunWith(value, command);

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, option + " requires a file path.");
        _harness.Phone.Calls.ShouldBeEmpty();
    }

    /// <inheritdoc />
    public void Dispose() => _harness.Dispose();
}
