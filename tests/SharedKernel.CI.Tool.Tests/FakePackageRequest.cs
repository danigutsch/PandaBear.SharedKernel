namespace SharedKernel.CI.Tool.Tests;

/// <summary>One request that reached a <see cref="FakePackageRegistry"/>.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Address">The absolute address.</param>
/// <param name="Authorization">The <c>Authorization</c> header as sent, or <see langword="null"/> without one.</param>
internal sealed record FakePackageRequest(string Method, string Address, string? Authorization);
