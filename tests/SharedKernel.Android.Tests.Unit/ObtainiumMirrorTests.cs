using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests what is read from the files of Obtainium.</summary>
[Trait(TestTraitNames.CapabilityName, "ObtainiumCapture")]
public sealed class ObtainiumMirrorTests : IDisposable
{
    private readonly FakePhone _phone = new();

    [LinuxFact]
    public async Task A_snapshot_is_sorted_and_has_no_settings()
    {
        // Arrange
        _phone.Track("b", """{"url":"u","id":"org.example.b"}""");
        _phone.Track("a", """{"id":"org.example.z","nested":{"b":1,"a":2}}""");

        // Act
        var mirror = await _phone.ReadMirror();

        // Assert
        mirror.Count.ShouldBe(2);
        Encoding.UTF8.GetString(mirror.ToSnapshot(2, DateTimeOffset.UnixEpoch)).ReplaceLineEndings("\n").ShouldBe("""
            {
              "appVersion": "0.0.0",
              "apps": [
                {
                  "id": "org.example.b",
                  "url": "u"
                },
                {
                  "id": "org.example.z",
                  "nested": {
                    "a": 2,
                    "b": 1
                  }
                }
              ],
              "exportedAt": "1970-01-01T00:00:00+00:00",
              "schemaVersion": 2,
              "settings": null
            }

            """.ReplaceLineEndings("\n"));
    }

    [LinuxFact]
    public async Task A_snapshot_without_time_is_equal_for_equal_apps()
    {
        // Arrange
        _phone.Track("a", """{"id":"org.example.a","b":1}""");
        var first = await _phone.ReadMirror();
        _phone.Track("a", """{"b":1,"id":"org.example.a"}""");

        // Act
        var second = await _phone.ReadMirror();

        // Assert
        second.ToSnapshot(2, observed: null).ShouldBe(first.ToSnapshot(2, observed: null));
    }

    [LinuxFact]
    public async Task An_empty_directory_has_no_apps()
    {
        // Act
        var mirror = await _phone.ReadMirror();

        // Assert
        mirror.Count.ShouldBe(0);
    }

    [LinuxFact]
    public async Task A_symbolic_link_stops_the_read()
    {
        // Arrange
        File.CreateSymbolicLink(Path.Combine(_phone.Settings.MirrorDirectory, "a.json"), "/dev/null");

        // Act, Assert
        Func<Task> act = async () => await _phone.ReadMirror();
        await act.ShouldThrow<IOException>();
    }

    [LinuxFact]
    public async Task A_missing_directory_stops_the_read()
    {
        // Arrange
        Directory.Delete(_phone.Settings.MirrorDirectory);

        // Act, Assert
        Func<Task> act = async () => await _phone.ReadMirror();
        await act.ShouldThrow<IOException>();
    }

    [Theory]
    [InlineData("{\"id\":\"a\"}", "incomplete")]
    [InlineData("3\0", "not a JSON object")]
    [InlineData("{\"id\":\"a\",\"id\":\"b\"}\0", "not valid JSON")]
    [InlineData("{}\0", "id must be text")]
    [InlineData("{\"id\":\"a\"}\0{\"id\":\"a\"}\0", "shares its id")]
    public void An_invalid_record_is_refused(string records, string expected)
    {
        // Act
        Func<object?> act = () => ObtainiumMirror.Parse(records);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Apps_above_16_mebibytes_stop_the_read()
    {
        // Arrange
        _phone.Track("a", $$"""{"id":"a","name":"{{new string('a', 16 * 1024 * 1024)}}"}""");

        // Act, Assert
        Func<Task> act = async () => await _phone.ReadMirror();
        await act.ShouldThrow<InvalidOperationException>();
    }

    [LinuxFact]
    public async Task A_path_with_shell_characters_is_only_a_path()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        var mirror = Path.Combine(directory.Path, "a b;$(touch pwned)`touch pwned`'\"&");
        Directory.CreateDirectory(mirror);
        await File.WriteAllTextAsync(Path.Combine(mirror, "a.json"), """{"id":"a"}""", TestContext.Current.CancellationToken);

        // Act
        var read = await ObtainiumMirror.Read(await _phone.Open(), new ObtainiumSettings { MirrorDirectory = mirror }, TestContext.Current.CancellationToken);

        // Assert
        read.Count.ShouldBe(1);
        Directory.GetFileSystemEntries(mirror).ShouldHaveSingleItem();
    }

    /// <inheritdoc />
    public void Dispose() => _phone.Dispose();
}
