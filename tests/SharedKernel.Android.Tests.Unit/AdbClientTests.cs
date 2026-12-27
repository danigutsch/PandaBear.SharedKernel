namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests which phone is selected.</summary>
[Trait(TestTraitNames.CapabilityName, "PhoneSelection")]
public sealed class AdbClientTests : IDisposable
{
    private const string Endpoint = "phone.example.invalid:5555";
    private const string SecondUsb = "fixture-second-usb";
    private static readonly AdbSettings Endpoints = new([Endpoint], hardwareSerial: FakePhone.Hardware);

    private readonly FakePhone _phone = new();

    [Fact]
    public async Task The_only_attached_phone_is_selected()
    {
        // Act
        var selection = await _phone.Select(new AdbSettings());

        // Assert
        selection.Status.ShouldBe(PhoneSelectionStatus.Attached);
        selection.Device.ShouldNotBeNull().Serial.Value.ShouldBe(FakePhone.Transport);
    }

    [Theory]
    [InlineData("unauthorized")]
    [InlineData("offline")]
    public async Task A_phone_that_is_not_ready_counts_as_absent(string state)
    {
        // Arrange
        _phone.Attached.Clear();
        _phone.Attached.Add($"{FakePhone.Transport}\t{state}");

        // Act
        var selection = await _phone.Select(new AdbSettings());

        // Assert
        selection.Status.ShouldBe(PhoneSelectionStatus.Absent);
        selection.Device.ShouldBeNull();
    }

    [Fact]
    public async Task Another_attached_phone_never_replaces_the_requested_one()
    {
        // Act
        var selection = await _phone.Select(new AdbSettings(), "fixture-other");

        // Assert
        selection.Status.ShouldBe(PhoneSelectionStatus.Absent);
    }

    [Fact]
    public async Task Opening_an_absent_phone_fails_without_its_serial()
    {
        // Arrange
        var serial = AdbSerial.Create("fixture-other").ShouldBeSuccess();

        // Act
        Func<Task> act = async () => await _phone.Client.Open(serial, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldNotContain("fixture-other", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(FakePhone.Hardware)]
    [InlineData("fixture-other-hardware")]
    public async Task Without_an_expected_phone_the_usb_transport_is_selected_and_the_network_one_is_not_asked(string hardware)
    {
        // Arrange
        _phone.Attached.Add($"{Endpoint}\tdevice");
        _phone.OtherHardware[Endpoint] = hardware;

        // Act
        var selection = await _phone.Select(new AdbSettings());

        // Assert
        selection.Device.ShouldNotBeNull().Serial.Value.ShouldBe(FakePhone.Transport);
        _phone.Calls.ShouldNotContain(static call => call.Contains(Endpoint));
    }

    [Fact]
    public async Task Two_transports_of_the_expected_phone_select_the_usb_one()
    {
        // Arrange
        _phone.Attached.Insert(0, $"{Endpoint}\tdevice");

        // Act
        var selection = await _phone.Select(new AdbSettings(hardwareSerial: FakePhone.Hardware));

        // Assert
        selection.Device.ShouldNotBeNull().Serial.Value.ShouldBe(FakePhone.Transport);
    }

    [Fact]
    public async Task A_usb_and_a_network_phone_that_differ_need_a_serial_when_one_is_expected()
    {
        // Arrange
        _phone.Attached.Add($"{Endpoint}\tdevice");
        _phone.OtherHardware[Endpoint] = "fixture-other-hardware";

        // Act
        Func<Task> act = async () => await _phone.Select(new AdbSettings(hardwareSerial: FakePhone.Hardware));
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Select one with its serial", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_discovered_network_transport_does_not_come_before_the_usb_one()
    {
        // Arrange
        _phone.Attached.Insert(0, "adb-fixture._adb-tls-connect._tcp\tdevice");

        // Act
        var selection = await _phone.Select(new AdbSettings());

        // Assert
        selection.Device.ShouldNotBeNull().Serial.Value.ShouldBe(FakePhone.Transport);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("0123456789ABCDEF")]
    [InlineData("0123456789abcdef")]
    [InlineData("00000000")]
    public async Task Two_transports_with_a_placeholder_serial_are_not_one_phone(string hardware)
    {
        // Arrange
        _phone.Attached.Add($"{SecondUsb}\tdevice");
        _phone.OtherHardware[SecondUsb] = hardware;
        _phone.OtherHardware[FakePhone.Transport] = hardware;

        // Act
        Func<Task> act = async () => await _phone.Select(new AdbSettings());
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Select one with its serial", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("fixture-other-hardware")]
    [InlineData("")]
    public async Task Two_phones_need_a_serial(string hardware)
    {
        // Arrange
        _phone.Attached.Add($"{SecondUsb}\tdevice");
        _phone.OtherHardware[SecondUsb] = hardware;
        _phone.OtherHardware[FakePhone.Transport] = string.IsNullOrEmpty(hardware) ? string.Empty : FakePhone.Hardware;

        // Act
        Func<Task> act = async () => await _phone.Select(new AdbSettings());
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Select one with its serial", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_permission_to_connect_an_endpoint_is_only_reported()
    {
        // Arrange
        _phone.Attached.Clear();

        // Act
        var selection = await _phone.Select(Endpoints, connect: false);

        // Assert
        selection.Status.ShouldBe(PhoneSelectionStatus.ConnectionPending);
        _phone.Calls.ShouldNotContain(static call => call[0] == "connect");
    }

    [Fact]
    public async Task Without_permission_to_connect_an_endpoint_still_needs_the_hardware_serial()
    {
        // Arrange
        _phone.Attached.Clear();

        // Act
        Func<Task> act = async () => await _phone.Select(new AdbSettings([Endpoint]), connect: false);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("adb.hardwareSerial", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Endpoints_are_tried_in_order_until_one_connects()
    {
        // Arrange
        _phone.Attached.Clear();
        _phone.Reachable.Add(Endpoint);

        // Act
        var selection = await _phone.Select(new AdbSettings(["first.example.invalid:5555", Endpoint, "last.example.invalid:5555"], hardwareSerial: FakePhone.Hardware));

        // Assert
        selection.Device.ShouldNotBeNull().Serial.Value.ShouldBe(Endpoint);
        _phone.Calls.Count(static call => call[0] == "connect").ShouldBe(2);
    }

    [Fact]
    public async Task No_endpoint_that_connects_means_no_phone()
    {
        // Arrange
        _phone.Attached.Clear();

        // Act
        var selection = await _phone.Select(Endpoints);

        // Assert
        selection.Status.ShouldBe(PhoneSelectionStatus.Absent);
    }

    [Fact]
    public async Task A_discovered_port_is_used_on_the_configured_host_only()
    {
        // Arrange
        _phone.Attached.Clear();
        _phone.Services = "List of discovered mdns services\nadb-a\t_adb-tls-pairing._tcp\t192.0.2.7:4000\nadb-b\t_adb-tls-connect._tcp.\t192.0.2.7:4001\nadb-c\t_adb-tls-connect._tcp\tnot an endpoint\n";
        _phone.Reachable.Add("phone.example.invalid:4001");

        // Act
        var selection = await _phone.Select(new AdbSettings(mdnsHost: "phone.example.invalid", hardwareSerial: FakePhone.Hardware));

        // Assert
        selection.Device.ShouldNotBeNull().Serial.Value.ShouldBe("phone.example.invalid:4001");
        _phone.Calls.Where(static call => call[0] == "connect").ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-e")]
    [InlineData("two words")]
    [InlineData("line\nbreak")]
    public void A_serial_that_adb_could_misread_is_refused(string? value)
    {
        // Act
        var result = AdbSerial.Create(value);

        // Assert
        result.IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public void The_program_needs_an_absolute_path()
    {
        // Act, Assert
        Func<object?> act = static () => new AdbClient("adb");
        act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_machine_without_adb_gets_a_clear_error()
    {
        // Act
        Func<object?> act = static () => AdbClient.Find(new ExecutableMap());
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("adb is not installed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_that_is_not_utf8_is_refused()
    {
        // Arrange
        _phone.Rewrite = static (_, _) => new CapturedProcessOutput(0, new byte[] { 0xFF }, string.Empty);
        _phone.Packages.System["com.example.one"] = (true, 0);
        var device = await _phone.Open();

        // Act
        Func<Task> act = async () => await new UserPackages(device, FakePhone.Hardware, 0).Observe("com.example.one", TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("not UTF-8", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, Endpoint)]
    [InlineData(true, null)]
    [InlineData(true, null, "adb-fixture._adb-tls-connect._tcp")]
    public async Task A_phone_on_the_network_needs_its_hardware_serial(bool isAttached, string? serial, params string[] others)
    {
        // Arrange
        _phone.Attached.Clear();
        _phone.Reachable.Add(Endpoint);
        _phone.Attached.AddRange((isAttached ? [Endpoint, .. others] : others).Select(static transport => transport + "\tdevice"));

        // Act
        Func<Task> act = async () => await _phone.Select(new AdbSettings([Endpoint]), serial);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("adb.hardwareSerial", StringComparison.Ordinal);
        _phone.Calls.ShouldNotContain(static call => call.Contains("shell") || call.Contains("connect"));
    }

    [Theory]
    [InlineData("fixture-usb", false)]
    [InlineData("phone.example.invalid:5555", true)]
    [InlineData("adb-fixture._adb-tls-connect._tcp", true)]
    public void A_serial_tells_whether_adb_uses_the_network(string value, bool expected)
    {
        // Act
        var serial = AdbSerial.Create(value).ShouldBeSuccess();

        // Assert
        serial.IsNetwork.ShouldBe(expected);
    }

    [Fact]
    public void Settings_do_not_expect_a_placeholder()
    {
        // Act, Assert
        Func<object?> act = static () => new AdbSettings().WithHardwareSerial(AdbSerial.Create("unknown").ShouldBeSuccess());
        act.ShouldThrow<ArgumentException>();
    }

    /// <inheritdoc />
    public void Dispose() => _phone.Dispose();
}
