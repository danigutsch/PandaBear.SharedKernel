namespace SharedKernel.Workstation;

/// <summary>A kind whose content follows from the files alone.</summary>
/// <param name="render">Makes the content.</param>
internal sealed class ComputedFileKind(Func<HomeFileContext, ReadOnlyMemory<byte>> render) : IHomeFileKind
{
    /// <inheritdoc />
    public Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken) => Task.FromResult(render(context));
}
