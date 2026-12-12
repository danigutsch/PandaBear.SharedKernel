namespace SharedKernel.CI;

/// <summary>Decides which test projects may cover a source project; changed lines count only when an owning test project hit them.</summary>
/// <param name="Owners">Explicit ownership that adds to the default, which gives <c>X.Tests</c> and <c>X.Tests.&lt;Type&gt;</c> the source project <c>X</c>.</param>
/// <param name="NonOwners">Patterns for the names of test projects that own nothing, such as shared test hosts.</param>
public sealed record CoverageOwnership(IReadOnlyList<CoverageOwner>? Owners = null, IReadOnlyList<string>? NonOwners = null);
