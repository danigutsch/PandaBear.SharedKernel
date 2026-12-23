namespace SharedKernel.GitHubApp;

/// <summary>One line of a credential check.</summary>
/// <param name="IsProblem">Whether the line reports something that must be fixed.</param>
/// <param name="Message">What was found. It never holds key material.</param>
public sealed record CredentialFinding(bool IsProblem, string Message);
