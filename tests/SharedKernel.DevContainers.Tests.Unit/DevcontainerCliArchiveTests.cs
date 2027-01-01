namespace SharedKernel.DevContainers.Tests.Unit;

/// <summary>Tests the archive checks of the pinned Node.js and Dev Container CLI bootstrap.</summary>
public sealed class DevcontainerCliArchiveTests
{
    [Fact]
    public async Task Node_archive_whose_node_is_a_link_is_rejected()
    {
        // Arrange
        using var run = new DevcontainerCliBootstrapRun();
        var node = DevcontainerCliArchive.Create(new DevcontainerCliArchiveEntry($"node-v{DevcontainerCliArchive.NodeVersion}-linux-x64/bin/node", LinkTarget: "/bin/sh"));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await run.Bootstrap(node, DevcontainerCliArchive.CliArchive()));

        // Assert
        exception.Message.ShouldContain("regular file", StringComparison.Ordinal);
        run.ShouldHaveLeftNoFiles();
    }

    [Fact]
    public async Task Node_archive_without_node_is_rejected()
    {
        // Arrange
        using var run = new DevcontainerCliBootstrapRun();
        var node = DevcontainerCliArchive.Create(new DevcontainerCliArchiveEntry($"node-v{DevcontainerCliArchive.NodeVersion}-linux-x64/README.md", "readme"));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await run.Bootstrap(node, DevcontainerCliArchive.CliArchive()));

        // Assert
        exception.Message.ShouldContain("bin/node", StringComparison.Ordinal);
        run.ShouldHaveLeftNoFiles();
    }

    [Theory]
    [InlineData("package/../../escape.js")]
    [InlineData("/escape.js")]
    [InlineData("other/escape.js")]
    [InlineData("package/./escape.js")]
    public async Task Cli_archive_entry_outside_the_package_is_rejected(string name)
    {
        // Arrange
        using var run = new DevcontainerCliBootstrapRun();
        var cli = DevcontainerCliArchive.Create(
            new DevcontainerCliArchiveEntry("package/devcontainer.js", "require('./dist');"),
            new DevcontainerCliArchiveEntry(name, "escaped"));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await run.Bootstrap(DevcontainerCliArchive.NodeArchive("#!/bin/sh\n"), cli));

        // Assert
        exception.Message.ShouldContain("unsafe path", StringComparison.Ordinal);
        run.ShouldHaveLeftNoFiles();
    }

    [Fact]
    public async Task Cli_archive_link_is_rejected()
    {
        // Arrange
        using var run = new DevcontainerCliBootstrapRun();
        var cli = DevcontainerCliArchive.Create(
            new DevcontainerCliArchiveEntry("package/devcontainer.js", "require('./dist');"),
            new DevcontainerCliArchiveEntry("package/link.js", LinkTarget: "/etc/passwd"));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await run.Bootstrap(DevcontainerCliArchive.NodeArchive("#!/bin/sh\n"), cli));

        // Assert
        exception.Message.ShouldContain("regular file", StringComparison.Ordinal);
        run.ShouldHaveLeftNoFiles();
    }

    [Fact]
    public async Task Cli_archive_without_the_entry_point_is_rejected()
    {
        // Arrange
        using var run = new DevcontainerCliBootstrapRun();
        var cli = DevcontainerCliArchive.Create(new DevcontainerCliArchiveEntry("package/package.json", "{}"));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await run.Bootstrap(DevcontainerCliArchive.NodeArchive("#!/bin/sh\n"), cli));

        // Assert
        exception.Message.ShouldContain("package/devcontainer.js", StringComparison.Ordinal);
        run.ShouldHaveLeftNoFiles();
    }
}
