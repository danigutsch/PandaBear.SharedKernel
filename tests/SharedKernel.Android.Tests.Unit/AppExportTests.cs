using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests exports that apps wrote.</summary>
[Trait(TestTraitNames.CapabilityName, "AppExport")]
public sealed class AppExportTests : IDisposable
{
    private static readonly CaptureSettings Feeds = new("feeds", "Sync/phone", "feeds-*.json", "phone/feeds.sops.json", ["accounts"]);

    private readonly ExportDirectory _home = new();

    [Fact]
    public async Task The_newest_matching_file_counts()
    {
        // Arrange
        _home.Add("feeds-2.json", """{"b":1,"accounts":[],"a":{"accounts":3}}""", new DateTime(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc));
        _home.Add("feeds-3.json", "{}", new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        _home.Add("other.json", "{}", new DateTime(2020, 1, 3, 0, 0, 0, DateTimeKind.Utc));

        // Act
        using var export = await AppExport.ReadLatest(_home.Path, Feeds, TestContext.Current.CancellationToken);

        // Assert
        Encoding.UTF8.GetString(export.ShouldNotBeNull().Content.Span).ReplaceLineEndings("\n").ShouldBe("{\n  \"a\": {\n    \"accounts\": 3\n  },\n  \"b\": 1\n}\n");
    }

    [Fact]
    public async Task A_missing_directory_has_no_export()
    {
        // Act
        using var export = await AppExport.ReadLatest(_home.Path, Feeds, TestContext.Current.CancellationToken);

        // Assert
        export.ShouldBeNull();
    }

    [SymbolicLinkFact]
    public async Task A_symbolic_link_is_refused()
    {
        // Arrange
        _home.Add("other.json", "{}", DateTime.UnixEpoch);
        File.CreateSymbolicLink(Path.Combine(_home.Path, "Sync/phone/feeds-1.json"), Path.Combine(_home.Path, "Sync/phone/other.json"));

        // Act, Assert
        Func<Task> act = async () => await AppExport.ReadLatest(_home.Path, Feeds, TestContext.Current.CancellationToken);
        await act.ShouldThrow<InvalidOperationException>();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("PRIVATE")]
    [InlineData("""{"PRIVATE":1,"PRIVATE":2}""")]
    public void An_invalid_export_is_refused_without_its_content(string export)
    {
        // Act
        Func<object?> act = () => AppExport.Normalize(Encoding.UTF8.GetBytes(export), []);
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ToString().ShouldNotContain("PRIVATE", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_export_above_16_mebibytes_is_refused()
    {
        // Arrange
        _home.Add("feeds-1.json", "{}" + new string(' ', (16 * 1024 * 1024) - 1), DateTime.UnixEpoch);

        // Act
        Func<Task> act = async () => await AppExport.ReadLatest(_home.Path, Feeds, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("larger than 16 MiB", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_export_from_the_future_is_refused()
    {
        // Arrange
        _home.Add("feeds-1.json", "{}", TimeProvider.System.GetUtcNow().UtcDateTime.AddDays(1));

        // Act
        Func<Task> act = async () => await AppExport.ReadLatest(_home.Path, Feeds, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("future", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_name_that_cannot_be_used_is_reported()
    {
        // Arrange
        _home.Add("feeds-12:30.json", "{}", DateTime.UnixEpoch);

        // Act
        Func<Task> act = async () => await AppExport.ReadLatest(_home.Path, Feeds, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("the name of the newest export", StringComparison.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public void Dispose() => _home.Dispose();
}
