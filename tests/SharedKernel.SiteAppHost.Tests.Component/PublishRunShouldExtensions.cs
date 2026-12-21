namespace SharedKernel.SiteAppHost.Tests.Component;

/// <summary>States what a test expects of a publication, in the caller's words.</summary>
internal static class PublishRunShouldExtensions
{
    /// <summary>Asserts that the publication succeeded and returns the native Compose file it wrote.</summary>
    /// <param name="run">The publication.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The text of the Compose file.</returns>
    public static async Task<string> ShouldHavePublished(this PublishRun run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.ExitCode.ShouldBe(0, "the publication must succeed");
        return await File.ReadAllTextAsync(run.ComposePath, ct);
    }
}
