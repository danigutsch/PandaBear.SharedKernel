namespace SharedKernel.AI.Models;

/// <summary>The rules that every model request has to follow.</summary>
/// <param name="FreeOnly">Whether only models that cost nothing can be used.</param>
/// <param name="Data">The least protection that prompts and answers need.</param>
public sealed record ModelMode(bool FreeOnly, DataProtection Data);
