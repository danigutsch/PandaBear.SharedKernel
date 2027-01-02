namespace PackagedQuality.Sample;

/// <summary>Uses each packed test support library once.</summary>
public sealed class PackagedTestSupportTests
{
    [Fact]
    public void A_temporary_directory_is_removed_after_use()
    {
        // Arrange
        string path;

        // Act
        using (var directory = new TemporaryDirectory())
        {
            path = directory.Path;
            Directory.Exists(path).ShouldBeTrue();
        }

        // Assert
        Directory.Exists(path).ShouldBeFalse();
    }

    [Fact]
    public async Task A_response_has_the_content_of_the_test()
    {
        // Arrange
        using var response = HttpResponseFactory.Json("""{ "name": "sample" }""");

        // Act
        var content = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        // Assert
        content.ShouldBe("""{ "name": "sample" }""");
    }

    [LinuxFact]
    public void A_linux_test_runs_only_on_linux()
    {
        // Act
        var separator = Path.DirectorySeparatorChar;

        // Assert
        separator.ShouldBe('/');
    }
}
