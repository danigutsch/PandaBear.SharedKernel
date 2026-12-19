namespace SharedKernel.Repositories;

/// <summary>Who a commit names as its author and committer.</summary>
/// <param name="Name">The name.</param>
/// <param name="Email">The email address.</param>
public sealed record GitAuthor(string Name, string Email);
