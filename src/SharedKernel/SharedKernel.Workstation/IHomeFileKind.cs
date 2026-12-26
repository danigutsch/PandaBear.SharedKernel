namespace SharedKernel.Workstation;

/// <summary>
/// A kind of <see cref="HomeFile"/> that the host of a <see cref="HomeFilesStep"/> adds, such as the merge of a settings format that only it
/// knows. The step reads and writes the files, compares the target again before it writes, and gives it owner-only permissions.
/// </summary>
public interface IHomeFileKind
{
    /// <summary>
    /// Returns the complete content that the target should have. It changes nothing. Returning <see cref="HomeFileContext.Installed"/>
    /// means that the target needs no change.
    /// </summary>
    /// <param name="context">The source and the installed target.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The content.</returns>
    /// <exception cref="InvalidOperationException">The content cannot be made. The message must not quote a file that can hold a secret.</exception>
    Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken);
}
