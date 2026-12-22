namespace SharedKernel.CI.Tool.Tests;

/// <summary>Assertions on what <c>stage-candidate</c> left on disk.</summary>
internal static class CandidateStagingShouldExtensions
{
    /// <summary>Verifies that the output directory was never created, so nothing was staged.</summary>
    public static void ShouldHaveNoOutput(this CandidateStagingScope scope, string userMessage = "") =>
        Directory.Exists(scope.Output).ShouldBeFalse(userMessage);

    /// <summary>Verifies that no download or extraction directory was left behind.</summary>
    public static void ShouldHaveRemovedScratch(this CandidateStagingScope scope) =>
        scope.ScratchDirectories().ShouldBeEmpty();
}
