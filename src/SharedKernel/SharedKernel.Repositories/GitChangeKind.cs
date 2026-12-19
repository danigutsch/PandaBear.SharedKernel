namespace SharedKernel.Repositories;

/// <summary>What happened to a file between two commits.</summary>
public enum GitChangeKind
{
    /// <summary>The file is new.</summary>
    Added,

    /// <summary>The content, the mode or the type changed.</summary>
    Modified,

    /// <summary>The file is gone.</summary>
    Deleted,
}
