using System.CommandLine;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Renders a registry reference between two marker lines of a document. The declaration, the registry and the document are all read and the rendering is
/// complete before anything is written, and only the lines between the markers change. Exit codes: 0 the block is current (or was just written),
/// 1 the block is stale under <c>verify</c>, or anything could not be read or rendered.
/// </summary>
internal static class SecretsDocOperator
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Renders the block, and writes the document unless <paramref name="write"/> is <see langword="false"/>.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="write">Whether to replace the block; otherwise the document is only compared.</param>
    /// <param name="ct">Cancels the run.</param>
    internal static async Task<int> Run(InvocationConfiguration io, string path, bool write, CancellationToken ct)
    {
        SecretsHygieneSite site;
        try
        {
            site = await SecretsHygieneSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid secrets declaration: " + ex.Message : "Invalid secrets declaration.").AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (site.Document is not { } section)
        {
            await io.Error.WriteLineAsync("The declaration has no document section, so nothing is rendered.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        try
        {
            var registry = SecretsDocReader.Registry(await EndpointFiles.ReadText(site.Directory, section.Registry, ct).ConfigureAwait(false));
            var current = await EndpointFiles.ReadText(site.Directory, section.Target, ct).ConfigureAwait(false);
            var updated = SecretsDocBlock.Replace(current, section.Begin, section.End, SecretsDocRenderer.Render(section, registry));
            return await Conclude(io, section, RepositoryPath.Parse(section.Target).ResolveUnder(site.Directory), current, updated, write, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            await io.Error.WriteLineAsync((ex is UnauthorizedAccessException ? "Registry reference failed: access was denied." : "Registry reference failed: " + ex.Message).AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task<int> Conclude(InvocationConfiguration io, SecretsDocSection section, string target, string current, string updated, bool write, CancellationToken ct)
    {
        if (updated == current)
        {
            await io.Output.WriteLineAsync($"{section.Target}: registry reference already current".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        if (!write)
        {
            await io.Error.WriteLineAsync($"{section.Target}: registry reference is stale; run 'secrets doc generate' with the same declaration".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        AtomicFile.Replace(target, Utf8.GetBytes(updated));
        await io.Output.WriteLineAsync($"{section.Target}: registry reference re-rendered".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
