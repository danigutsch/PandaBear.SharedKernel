namespace SharedKernel.Inventory.Tool;

/// <summary>One file that a generator produced, complete, and where it belongs.</summary>
/// <param name="Output">The repository-relative path, relative to the declaration's directory.</param>
/// <param name="Content">The exact bytes: UTF-8, line feeds, a final line feed.</param>
/// <param name="Private">Whether the file names an account and a host and is therefore written readable by its owner only.</param>
internal sealed record GeneratedFile(string Output, byte[] Content, bool Private);
