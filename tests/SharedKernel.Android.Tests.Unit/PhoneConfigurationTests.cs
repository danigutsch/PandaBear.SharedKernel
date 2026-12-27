namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests what the configuration accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "PhoneConfiguration")]
public sealed class PhoneConfigurationTests : IDisposable
{
    private readonly ConfigurationRepository _repository = new();

    [Fact]
    public async Task A_missing_file_gives_the_defaults()
    {
        // Act
        var configuration = await _repository.Read(json: null);

        // Assert
        configuration.Obtainium.Package.ShouldBe("dev.imranr.obtainium");
        configuration.Obtainium.LinkLimit.ShouldBe(30000);
        configuration.Releases.ShouldBe(new ReleaseSettings(20, 20));
        configuration.Captures.ShouldBeEmpty();
        configuration.Adb.Endpoints.ShouldBeNull();
    }

    [Fact]
    public async Task Settings_override_the_defaults()
    {
        // Act
        var configuration = await _repository.Read("""
            {
              "version": 1,
              "adb": { "endpoints": ["phone.example.invalid:5555", "[2001:db8::1]:5555"], "mdnsHost": "phone.example.invalid" },
              "obtainium": { "package": "org.example.obtainium", "mirrorDirectory": "/sdcard/example", "importFile": "/sdcard/example.json", "exportDocument": "phone/export.sops.json", "exactRecipients": 2 },
              "releases": { "window": 5, "captureWindow": 30 },
              "captures": [{ "name": "feeds", "directory": "Sync/phone", "pattern": "feeds-*.json", "document": "phone/feeds.sops.json", "omitMembers": ["accounts"] }]
            }
            """);

        // Assert
        configuration.Obtainium.Package.ShouldBe("org.example.obtainium");
        configuration.Releases.ShouldBe(new ReleaseSettings(5, 30));
        configuration.GetCapture("feeds").Directory.ShouldBe("Sync/phone");
    }

    [Theory]
    [InlineData("""{ "version": 2 }""", "$.version")]
    [InlineData("""{ "version": 1, "adb": { "endpoints": ["phone.example.invalid"] } }""", "$.adb.endpoints")]
    [InlineData("""{ "version": 1, "adb": { "endpoints": ["-H:1"] } }""", "$.adb.endpoints")]
    [InlineData("""{ "version": 1, "adb": { "endpoints": [null] } }""", "$.adb.endpoints")]
    [InlineData("""{ "version": 1, "adb": { "mdnsHost": "a b" } }""", "$.adb.mdnsHost")]
    [InlineData("""{ "version": 1, "adb": { "hardwareSerial": "unknown" } }""", "$.adb.hardwareSerial")]
    [InlineData("""{ "version": 1, "adb": { "hardwareSerial": "-e" } }""", "$.adb.hardwareSerial")]
    [InlineData("""{ "version": 1, "packages": { "protected": ["android"] } }""", "$.packages.protected")]
    [InlineData("""{ "version": 1, "packages": { "protected": [null] } }""", "$.packages.protected")]
    [InlineData("""{ "version": 1, "obtainium": { "package": "obtainium" } }""", "$.obtainium.package")]
    [InlineData("""{ "version": 1, "obtainium": { "mirrorDirectory": "/sdcard/../data" } }""", "$.obtainium.mirrorDirectory")]
    [InlineData("""{ "version": 1, "obtainium": { "importFile": "/import.json" } }""", "$.obtainium.importFile")]
    [InlineData("""{ "version": 1, "obtainium": { "linkLimit": 99 } }""", "$.obtainium.linkLimit")]
    [InlineData("""{ "version": 1, "obtainium": { "snapshotSchemaVersion": 0 } }""", "$.obtainium.snapshotSchemaVersion")]
    [InlineData("""{ "version": 1, "obtainium": { "declarationDocument": "/a.json" } }""", "$.obtainium.declarationDocument")]
    [InlineData("""{ "version": 1, "obtainium": { "exportDocument": "../a.json" } }""", "$.obtainium.exportDocument")]
    [InlineData("""{ "version": 1, "obtainium": { "exactRecipients": 0 } }""", "$.obtainium.exactRecipients")]
    [InlineData("""{ "version": 1, "obtainium": { "sameAudienceDocuments": ["../a"] } }""", "$.obtainium.sameAudienceDocuments")]
    [InlineData("""{ "version": 1, "releases": { "window": 101 } }""", "$.releases.window")]
    [InlineData("""{ "version": 1, "releases": { "captureWindow": 0 } }""", "$.releases.captureWindow")]
    [InlineData("""{ "version": 1, "captures": [null] }""", "$.captures[0].value")]
    [InlineData("""{ "version": 1, "captures": [{ "name": "A", "directory": "a", "pattern": "a", "document": "a" }] }""", "$.captures[0].name")]
    [InlineData("""{ "version": 1, "captures": [{ "name": "a", "directory": "~/a", "pattern": "../a", "document": "a" }] }""", "$.captures[0].pattern")]
    [InlineData("""{ "version": 1, "captures": [{ "name": "a", "directory": "/a", "pattern": "a", "document": "a" }] }""", "$.captures[0].directory")]
    [InlineData("""{ "version": 1, "captures": [{ "name": "a", "directory": "a", "pattern": "a", "document": "/a" }] }""", "$.captures[0].document")]
    [InlineData("""{ "version": 1, "captures": [{ "name": "a", "directory": "a", "pattern": "a", "document": "a", "omitMembers": [null] }] }""", "$.captures[0].omitMembers")]
    [InlineData("""{ "version": 1, "captures": [{ "name": "a", "directory": "a", "pattern": "a", "document": "a" }, { "name": "a", "directory": "a", "pattern": "a", "document": "a" }] }""", "$.captures[1].name")]
    public async Task An_invalid_setting_is_named_by_its_path(string json, string path)
    {
        // Act
        Func<Task> act = async () => await _repository.Read(json);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(path, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_capture_is_refused()
    {
        // Arrange
        var configuration = await _repository.Read("""{ "version": 1 }""");

        // Act
        Func<object?> act = () => configuration.GetCapture("feeds");
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("declares no capture", StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _repository.Dispose();
}
