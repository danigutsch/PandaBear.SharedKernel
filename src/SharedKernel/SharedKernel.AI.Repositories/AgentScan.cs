namespace SharedKernel.AI.Repositories;

/// <summary>A scanner that runs on the changes of a coding agent and writes its results as SARIF 2.1.0.</summary>
/// <param name="Name">The name that reports show.</param>
/// <param name="Command">The program and its arguments, which no shell interprets.</param>
/// <param name="Sarif">The path of the SARIF file that the command writes, relative to the repository root.</param>
public sealed record AgentScan(string Name, IReadOnlyList<string> Command, string Sarif);
