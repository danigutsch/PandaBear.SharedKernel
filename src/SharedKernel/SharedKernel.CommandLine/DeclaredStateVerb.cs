namespace SharedKernel.CommandLine;

/// <summary>One verb of a declared-state command group, such as <c>plan</c>, <c>verify</c> or <c>apply</c>, and its help text.</summary>
/// <param name="Name">The verb, which becomes the subcommand name.</param>
/// <param name="Description">The help text of the subcommand.</param>
public sealed record DeclaredStateVerb(string Name, string Description);
