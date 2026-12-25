using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>A pending step and how to apply it.</summary>
/// <param name="Description">What the step does.</param>
/// <param name="Privilege">The privilege that the step needs.</param>
/// <param name="Apply">Applies the step.</param>
internal sealed record SetupStep(string Description, PackageChangePrivilege Privilege, Func<CancellationToken, Task<Result>> Apply);
