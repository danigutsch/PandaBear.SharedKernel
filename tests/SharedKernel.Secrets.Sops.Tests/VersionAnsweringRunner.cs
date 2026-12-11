namespace SharedKernel.Secrets.Sops.Tests;

/// <summary>Answers a version query with a given version line, without recording it, and passes every other request to the wrapped runner.</summary>
/// <param name="inner">The runner that sees every other request.</param>
/// <param name="version">What <c>sops --version</c> prints.</param>
internal sealed class VersionAnsweringRunner(IToolRunner inner, string version = "sops 3.13.0 (latest)\n") : IToolRunner
{
    /// <inheritdoc />
    public async Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken)
    {
        if (!request.Arguments.Contains("--version"))
        {
            return await inner.Run(request, cancellationToken);
        }

#pragma warning disable CA2000 // Ownership passes to the caller, which disposes the result.
        return new ToolResult(0, SecretBytes.CopyOf(System.Text.Encoding.UTF8.GetBytes(version)), string.Empty);
#pragma warning restore CA2000
    }

    /// <inheritdoc />
    public async Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken) => await inner.RunAttached(request, cancellationToken);
}
