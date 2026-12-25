namespace SharedKernel.CI.Forgejo;

/// <summary>The properties of one Forgejo commit status that the green tree search reads.</summary>
/// <param name="Context">The context, such as <c>check / test (pull_request)</c>.</param>
/// <param name="Status">The state: <c>pending</c>, <c>success</c>, <c>error</c>, <c>failure</c>, <c>warning</c>, or <c>skipped</c>.</param>
internal sealed record ForgejoCommitStatus(string Context, string Status);
