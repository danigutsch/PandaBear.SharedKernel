namespace SharedKernel.Repositories;

/// <summary>A value that the caller has to give, and that replaces <c>@@name@@</c> in the files of a pack.</summary>
/// <param name="Name">The name, in ASCII letters.</param>
/// <param name="Description">What the value is, for the message that asks for it.</param>
/// <param name="Kind"><c>text</c>, <c>image</c> for a container image pinned by digest, or <c>commit</c> for a full commit SHA.</param>
internal sealed record RepositoryPackValue(string Name, string Description, string Kind = RepositoryPackValue.Text)
{
    /// <summary>The kind of a value without a rule of its own.</summary>
    public const string Text = "text";

    /// <summary>The kind of a container image pinned by digest.</summary>
    public const string Image = "image";

    /// <summary>The kind of a full commit SHA.</summary>
    public const string Commit = "commit";
}
