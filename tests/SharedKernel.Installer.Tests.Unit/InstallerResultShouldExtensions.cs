using SharedKernel.Results;

namespace SharedKernel.Installer.Tests.Unit;

/// <summary>Names the expectations the installer tests have of a rendered seed.</summary>
internal static class InstallerResultShouldExtensions
{
    /// <summary>Asserts that the installer refused the input as invalid.</summary>
    /// <param name="result">The rendered seed result.</param>
    public static void ShouldBeInvalid(this Result<string> result) => result.Status.ShouldBe(ResultStatus.Invalid);
}
