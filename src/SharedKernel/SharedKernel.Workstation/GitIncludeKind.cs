namespace SharedKernel.Workstation;

/// <summary>A Git configuration that starts with the source and keeps everything that the user has in it.</summary>
/// <param name="git">Reads the configurations.</param>
internal sealed class GitIncludeKind(GitProgram git) : IHomeFileKind
{
    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var source = context.Source;
        if (source.IsEmpty || source.Span[^1] != '\n' || await git.List(source, cancellationToken).ConfigureAwait(false) is null)
        {
            throw new InvalidOperationException($"The source {context.File.Source} must be a Git configuration that ends with a complete line.");
        }

        if (context.Installed is not { } installed)
        {
            return source;
        }

        var mark = GitText.MarkLength(installed.Span);
        if (installed.Span[mark..].StartsWith(source.Span))
        {
            return installed;
        }

        byte[] content = [.. installed.Span[..mark], .. source.Span, .. installed.Span[mark..]];
        return await git.List(content.AsMemory(mark), cancellationToken).ConfigureAwait(false) is null
            ? throw new InvalidOperationException("Git cannot read the installed configuration after the source, so it was kept. Correct it first.")
            : content;
    }
}
