using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using SharedKernel.Android.Tests.Unit;
using SharedKernel.Secrets.Tests.Unit;

namespace SharedKernel.Android.Tool.Tests.Component;

/// <summary>Tests <c>obtainium render</c>, <c>deliver</c> and <c>capture</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "ObtainiumCommands")]
public sealed class ObtainiumCommandTests : IDisposable
{
    private static readonly string[] Files = ["--declaration", "apps.json", "--export", "export.json"];
    private static readonly string[] Documents = ["--secrets-root", "secrets", "--identity", "identity.txt"];
    private static readonly string[] Serial = ["--serial", FakePhone.Transport];
    private static readonly string[] Capture = ["--secrets-root", "secrets", "--state", "state"];
    private static readonly string[] CaptureApply = [.. Capture, "--rules-from-secrets-root"];

    private readonly PhoneHarness _harness = new();

    [Fact]
    public async Task A_rendered_file_is_current_afterwards()
    {
        // Act
        var before = await _harness.Run(["obtainium", "render", "plan", "--kind", "import", "--output", "import.json", .. Files]);
        var apply = await _harness.Run(["obtainium", "render", "apply", "--kind", "import", "--output", "import.json", .. Files]);
        var after = await _harness.Run(["obtainium", "render", "plan", "--kind", "import", "--output", "import.json", .. Files]);

        // Assert
        before.ExitCode.ShouldBe(ToolExitCodes.Failed);
        apply.ShouldSucceed();
        after.ShouldSucceed();
        before.Output.ShouldContain("1 declared apps are unknown", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_rendered_file_belongs_to_the_owner()
    {
        // Act
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Files]);

        // Assert
        File.GetUnixFileMode(_harness.PathOf("links.json")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Fact]
    public async Task Encrypted_documents_are_decrypted_by_apply_only()
    {
        // Arrange
        _harness.Encrypt("phone/apps.sops.json", PhoneHarness.Declaration);
        _harness.Encrypt("phone/export.sops.json", PhoneHarness.Export);
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Files]);

        // Act
        var plan = await _harness.Run(["obtainium", "render", "plan", "--kind", "links", "--output", "links.json", .. Documents]);
        var decryptedByPlan = _harness.Sops.Decryptions;
        var apply = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Documents]);

        // Assert
        plan.ExitCode.ShouldBe(ToolExitCodes.Failed);
        plan.Output.ShouldContain("Not compared", StringComparison.Ordinal);
        decryptedByPlan.ShouldBe(0);
        apply.ShouldSucceed();
        apply.Output.ShouldContain("The rendered file is current.", StringComparison.Ordinal);
        _harness.Sops.Decryptions.ShouldBe(2);
    }

    [Fact]
    public async Task A_delivery_plan_decrypts_nothing()
    {
        // Arrange
        _harness.Encrypt("phone/apps.sops.json", PhoneHarness.Declaration);
        _harness.Encrypt("phone/export.sops.json", PhoneHarness.Export);
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "import", "--output", "import.json", .. Files]);

        // Act
        var run = await _harness.Run(["obtainium", "deliver", "plan", "--kind", "import", "--reviewed", "import.json", .. Documents, .. Serial]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Output.ShouldContain("Not compared", StringComparison.Ordinal);
        _harness.Sops.Decryptions.ShouldBe(0);
        _harness.Phone.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_export_can_come_from_standard_input()
    {
        // Arrange
        _harness.Input = PhoneHarness.Export;

        // Act
        var run = await _harness.Run("obtainium", "render", "apply", "--kind", "import", "--output", "import.json", "--declaration", "apps.json", "--export", "-");

        // Assert
        run.ShouldSucceed();
    }

    [Fact]
    public async Task A_document_with_other_recipients_is_not_decrypted()
    {
        // Arrange
        _harness.Write("secrets/phone/apps.sops.json", SopsSamples.Json([TestRecipients.First]));

        // Act
        var run = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Documents]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "missing recipient");
    }

    [Fact]
    public async Task A_rule_with_another_number_of_recipients_is_refused()
    {
        // Arrange
        _harness.Encrypt("phone/apps.sops.json", PhoneHarness.Declaration);
        _harness.Configure(static configuration => configuration["obtainium"]!["exactRecipients"] = 3);

        // Act
        var run = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Documents]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "required number of recipients");
    }

    [Theory]
    [InlineData("secrets/import.json", "inside --secrets-root")]
    [InlineData("SECRETS/phone/import.json", "inside --secrets-root")]
    [InlineData("identity.txt", "one of the inputs")]
    public async Task An_output_in_the_wrong_place_is_refused(string output, string expected)
    {
        // Act
        var run = await _harness.Run(["obtainium", "render", "apply", "--kind", "import", "--output", output, .. Documents]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, expected);
    }

    [Theory]
    [InlineData("--declaration", "apps.json")]
    [InlineData("--secrets-root", "secrets")]
    [InlineData("--declaration", "apps.json", "--export", "export.json", "--rules-root", ".")]
    public async Task Incomplete_or_mixed_inputs_do_not_parse(params string[] inputs)
    {
        // Act
        var run = await _harness.Run(["obtainium", "render", "plan", "--kind", "import", "--output", "import.json", .. inputs]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("Pass either", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_reviewed_import_reaches_the_phone()
    {
        // Arrange
        string[] deliver = ["--kind", "import", "--reviewed", "import.json", .. Files, .. Serial];
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "import", "--output", "import.json", .. Files]);

        // Act
        var before = await _harness.Run(["obtainium", "deliver", "plan", .. deliver]);
        var apply = await _harness.Run(["obtainium", "deliver", "apply", .. deliver]);
        var after = await _harness.Run(["obtainium", "deliver", "plan", .. deliver]);

        // Assert
        before.ExitCode.ShouldBe(ToolExitCodes.Failed);
        apply.ShouldSucceed();
        after.ShouldSucceed();
        _harness.Phone.Settings.ImportFile.ShouldExistAsFile();
    }

    [LinuxFact]
    public async Task Reviewed_links_open_on_the_phone()
    {
        // Arrange
        string[] deliver = ["--kind", "links", "--reviewed", "links.json", .. Files, .. Serial];
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Files]);
        _harness.Phone.OnLink = link => _harness.Phone.Track("a" + _harness.Phone.Links.Count, ConfirmedApps.For(link));

        // Act
        var before = await _harness.Run(["obtainium", "deliver", "plan", .. deliver]);
        var apply = await _harness.Run(["obtainium", "deliver", "apply", .. deliver]);
        var after = await _harness.Run(["obtainium", "deliver", "plan", .. deliver]);

        // Assert
        before.ExitCode.ShouldBe(ToolExitCodes.Failed);
        before.Output.ShouldContain("Pending links: 2.", StringComparison.Ordinal);
        apply.ShouldSucceed();
        apply.Output.ShouldNotContain("obtainium://", StringComparison.Ordinal);
        after.ShouldSucceed();
    }

    [Fact]
    public async Task An_offline_plan_uses_no_phone()
    {
        // Arrange
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Files]);

        // Act
        var run = await _harness.Run(["obtainium", "deliver", "plan", "--kind", "links", "--offline", "--reviewed", "links.json", .. Files, .. Serial]);

        // Assert
        run.ShouldSucceed();
        _harness.Phone.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_differs_from_the_inputs_is_not_delivered()
    {
        // Arrange
        _harness.Write("import.json", "{\"apps\":[]}\n");

        // Act
        var run = await _harness.Run(["obtainium", "deliver", "apply", "--kind", "import", "--reviewed", "import.json", .. Files, .. Serial]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "differs from a new rendering");
        _harness.Phone.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("plan", "--offline")]
    [InlineData("apply", "--ack-timeout", "60")]
    public async Task Link_options_need_links(string verb, params string[] options)
    {
        // Act
        var run = await _harness.Run(["obtainium", "deliver", verb, "--kind", "import", "--reviewed", "import.json", .. options, .. Files, .. Serial]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "need --kind links");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("601")]
    public async Task A_timeout_out_of_range_does_not_parse(string seconds)
    {
        // Act
        var run = await _harness.Run(["obtainium", "deliver", "apply", "--kind", "links", "--ack-timeout", seconds, "--reviewed", "links.json", .. Files, .. Serial]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("from 1 to 600", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_capture_is_encrypted_once_for_the_same_apps()
    {
        // Arrange
        _harness.Phone.Track("a", """{"id":"org.example.first"}""");

        // Act
        var before = await _harness.Run(["obtainium", "capture", "plan", .. Capture]);
        var apply = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);
        var after = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);

        // Assert
        before.ExitCode.ShouldBe(ToolExitCodes.Failed);
        apply.ShouldSucceed();
        after.ShouldSucceed();
        after.Output.ShouldContain("is current", StringComparison.Ordinal);
        _harness.Sops.Plaintexts.ShouldHaveSingleItem().ShouldContain("exportedAt", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_absent_phone_has_no_result_unless_it_is_allowed()
    {
        // Arrange
        _harness.Phone.Attached.Clear();

        // Act
        var strict = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);
        var allowed = await _harness.Run(["obtainium", "capture", "apply", "--allow-absent", .. CaptureApply]);

        // Assert
        strict.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        allowed.ShouldSucceed();
    }

    [Fact]
    public async Task A_plan_reports_an_endpoint_and_does_not_connect()
    {
        // Arrange
        _harness.Phone.Attached.Clear();
        _harness.Configure(static configuration => configuration["adb"] = new JsonObject { ["endpoints"] = new JsonArray("phone.example.invalid:5555") });

        // Act
        var run = await _harness.Run(["obtainium", "capture", "plan", "--allow-absent", "--device-id", FakePhone.Hardware, .. Capture]);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        _harness.Phone.Calls.ShouldNotContain(static call => call[0] == "connect");
    }

    [Fact]
    public async Task A_command_without_its_document_names_the_setting()
    {
        // Arrange
        _harness.Configure(static configuration => configuration.Remove("obtainium"));

        // Act
        var capture = await _harness.Run(["obtainium", "capture", "plan", .. Capture]);
        var render = await _harness.Run(["obtainium", "render", "apply", "--kind", "links", "--output", "links.json", .. Documents]);

        // Assert
        capture.ShouldFail(ToolExitCodes.NoResult, "$.obtainium.exportDocument is required");
        render.ShouldFail(ToolExitCodes.NoResult, "$.obtainium.declarationDocument is required");
    }

    [Fact]
    public async Task A_canceled_command_says_so()
    {
        // Arrange
        using CancellationTokenSource source = new();
        await source.CancelAsync();

        // Act
        var run = await _harness.Run(source.Token, ["obtainium", "render", "plan", "--kind", "import", "--output", "import.json", .. Files]);

        // Assert
        run.ShouldFail(ToolExitCodes.Failed, "The command was canceled.");
    }

    [LinuxTheory]
    [InlineData("fixture-hardware", ToolExitCodes.Success)]
    [InlineData("fixture-other", ToolExitCodes.NoResult)]
    public async Task A_capture_checks_the_configured_phone(string hardware, int exitCode)
    {
        // Arrange
        _harness.Phone.Track("a", """{"id":"org.example.first"}""");
        _harness.Configure(configuration => configuration["adb"] = new JsonObject { ["hardwareSerial"] = hardware });

        // Act
        var run = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);

        // Assert
        run.ExitCode.ShouldBe(exitCode);
        run.Error.ShouldNotContain(hardware, StringComparison.Ordinal);
        _harness.Sops.Plaintexts.Count.ShouldBe(exitCode == ToolExitCodes.Success ? 1 : 0);
    }

    [LinuxFact]
    public async Task An_option_replaces_the_configured_phone()
    {
        // Arrange
        _harness.Phone.Track("a", """{"id":"org.example.first"}""");
        _harness.Configure(static configuration => configuration["adb"] = new JsonObject { ["hardwareSerial"] = "fixture-other" });

        // Act
        var run = await _harness.Run(["obtainium", "capture", "apply", "--device-id", FakePhone.Hardware, .. CaptureApply]);

        // Assert
        run.ShouldSucceed();
    }

    [LinuxTheory]
    [InlineData("import")]
    [InlineData("links")]
    public async Task Another_phone_gets_no_delivery(string kind)
    {
        // Arrange
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", kind, "--output", "reviewed.json", .. Files]);

        // Act
        var run = await _harness.Run(["obtainium", "deliver", "apply", "--kind", kind, "--reviewed", "reviewed.json", "--device-id", "fixture-other", .. Files, .. Serial]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Another phone answers now.");
        _harness.Phone.Settings.ImportFile.ShouldNotExistAsFile();
        _harness.Phone.Links.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("0123456789ABCDEF")]
    public async Task A_placeholder_names_no_phone(string hardware)
    {
        // Act
        var run = await _harness.Run(["obtainium", "capture", "plan", "--device-id", hardware, .. Capture]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "placeholder");
        _harness.Phone.Calls.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_phone_without_apps_does_not_replace_an_export()
    {
        // Arrange
        _harness.Phone.Track("a", """{"id":"org.example.first"}""");
        _ = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);
        File.Delete(Path.Combine(_harness.Phone.Settings.MirrorDirectory, "a.json"));

        // Act
        var refused = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);
        var allowed = await _harness.Run(["obtainium", "capture", "apply", "--allow-empty", .. CaptureApply]);
        var current = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);

        // Assert
        refused.ShouldFail(ToolExitCodes.NoResult, "--allow-empty");
        allowed.ShouldSucceed();
        current.ShouldSucceed();
        _harness.Sops.Plaintexts.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_phone_on_the_network_is_not_read_without_its_hardware_serial(bool isAttached)
    {
        // Arrange
        const string endpoint = "phone.example.invalid:5555";
        _harness.Phone.Attached.Clear();
        _harness.Phone.Reachable.Add(endpoint);
        if (isAttached)
        {
            _harness.Phone.Attached.Add(endpoint + "\tdevice");
        }

        _harness.Configure(static configuration => configuration["adb"] = new JsonObject { ["endpoints"] = new JsonArray(endpoint) });

        // Act
        var run = await _harness.Run(["obtainium", "capture", "apply", .. CaptureApply]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "--device-id");
        _harness.Phone.Calls.ShouldNotContain(static call => call.Contains("shell"));
    }

    [Fact]
    public async Task A_delivery_over_the_network_needs_the_hardware_serial()
    {
        // Arrange
        const string endpoint = "phone.example.invalid:5555";
        _harness.Phone.Attached.Add(endpoint + "\tdevice");
        _ = await _harness.Run(["obtainium", "render", "apply", "--kind", "import", "--output", "import.json", .. Files]);

        // Act
        var run = await _harness.Run(["obtainium", "deliver", "apply", "--kind", "import", "--reviewed", "import.json", "--serial", endpoint, .. Files]);
        var plan = await _harness.Run(["obtainium", "deliver", "plan", "--kind", "import", "--reviewed", "import.json", "--serial", endpoint, .. Files]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "--device-id");
        plan.ShouldFail(ToolExitCodes.NoResult, "--device-id");
        _harness.Phone.Calls.ShouldNotContain(static call => call.Contains(endpoint));
    }

    [LinuxFact]
    public async Task A_phone_on_the_network_is_captured_with_its_hardware_serial()
    {
        // Arrange
        const string endpoint = "phone.example.invalid:5555";
        _harness.Phone.Attached.Clear();
        _harness.Phone.Attached.Add(endpoint + "\tdevice");
        _harness.Phone.Track("a", """{"id":"org.example.first"}""");

        // Act
        var run = await _harness.Run(["obtainium", "capture", "apply", "--device-id", FakePhone.Hardware, .. CaptureApply]);

        // Assert
        run.ShouldSucceed();
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    public async Task A_selected_phone_on_the_network_is_not_captured_without_its_hardware_serial(string command)
    {
        // Arrange
        const string endpoint = "phone.example.invalid:5555";
        _harness.Phone.Attached.Add(endpoint + "\tdevice");

        // Act
        var run = await _harness.Run(["obtainium", "capture", command, "--serial", endpoint, "--secrets-root", "secrets", "--state", "state", "--rules-root", "secrets"]);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "--device-id");
        _harness.Phone.Calls.ShouldNotContain(static call => call.Contains(endpoint));
    }

    /// <inheritdoc />
    public void Dispose() => _harness.Dispose();
}
