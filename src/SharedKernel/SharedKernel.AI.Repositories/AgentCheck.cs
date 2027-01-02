namespace SharedKernel.AI.Repositories;

/// <summary>A check that the changes of a coding agent must pass, such as formatting or coverage.</summary>
/// <param name="Name">The name that reports show.</param>
/// <param name="Command">The program and its arguments, which no shell interprets.</param>
public sealed record AgentCheck(string Name, IReadOnlyList<string> Command);
