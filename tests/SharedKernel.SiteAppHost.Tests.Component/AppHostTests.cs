using SharedKernel.Testing;

namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>Exercises the packaged entry point and the real offline Aspire publisher.</summary>
public sealed class AppHostTests
{
    [Theory]
    [InlineData("", "lab-beryl")]
    [InlineData("alpha.yaml", "")]
    [InlineData("unavailable.yaml", "lab-beryl")]
    [InlineData("alpha.yaml", "another-host")]
    public async Task Rejects_an_unusable_site_or_host(string file, string host)
    {
        // Arrange
        var path = string.IsNullOrEmpty(file) ? "" : Path.Join(AppContext.BaseDirectory, "Sites", file);

        // Act
        var exit = await AppHost.Run(["--site", path, "--site-host", host]);

        // Assert
        exit.ShouldBe(1);
    }

    [Fact]
    public async Task Publishes_the_selected_site_through_the_entry_point()
    {
        // Arrange
        using var output = new TemporaryDirectory();
        var site = Path.Join(AppContext.BaseDirectory, "Sites", "alpha.yaml");

        // Act
        var exit = await AppHost.Run(["--operation", "publish", "--step", "publish", "--output-path", output.Path, "--site", site, "--site-host", "lab-beryl"]);

        // Assert
        exit.ShouldBe(0);
        var compose = await File.ReadAllTextAsync(Path.Join(output.Path, "docker-compose.yaml"), TestContext.Current.CancellationToken);
        compose.ShouldContain("alpha-forge:", StringComparison.Ordinal);
        compose.ShouldContain("https://git.alpha.example/", StringComparison.Ordinal);
        compose.ShouldContain("${ALPHA_DB_PASSWORD}", StringComparison.Ordinal);
        compose.ShouldNotContain("bravo-forge", StringComparison.Ordinal);
    }
}
