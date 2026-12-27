namespace SharedKernel.Secrets;

/// <summary>What <see cref="SopsDocumentReplacement.Replace"/> found or did.</summary>
public enum ReplaceOutcome
{
    /// <summary>The file already holds this content for exactly the recipients of its rule.</summary>
    Unchanged = 0,

    /// <summary>The file is missing, holds another content, or has no receipt on this machine. Nothing was written.</summary>
    Pending = 1,

    /// <summary>The file was encrypted again and replaced.</summary>
    Replaced = 2,
}
