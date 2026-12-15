namespace SharedKernel.Versioning;

/// <summary>
/// The outcome of <see cref="LockFilePolicy.Verify(string)"/>.
/// </summary>
/// <param name="ProjectCount">The number of project files that were checked.</param>
/// <param name="ExemptCount">How many of them <c>lockExemptProjects</c> lists.</param>
/// <param name="Issues">The findings, each naming its project, or none when the repository follows the policy.</param>
public sealed record LockFilePolicyReport(int ProjectCount, int ExemptCount, IReadOnlyList<string> Issues);
