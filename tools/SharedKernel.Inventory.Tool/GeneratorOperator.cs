using System.CommandLine;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one declaration, builds one generated file and writes it or checks it. Exit codes: 0 written or current, 1 stale copy, 2 invalid declaration or unreadable input.</summary>
internal static class GeneratorOperator
{
    private static readonly string[] KnownReadFailures = ["The file does not exist.", "The file cannot be read.", "The file is larger than 1 MiB.", "The file is not UTF-8 text."];

    /// <summary>Runs one generator.</summary>
    /// <param name="io">The invocation's writers.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="check">Whether to compare with the committed copy instead of writing.</param>
    /// <param name="build">Builds the file from the validated declaration.</param>
    /// <param name="ct">Cancels the run.</param>
    public static async Task<int> Run(InvocationConfiguration io, string path, bool check, Func<GeneratorSite, Task<GeneratedFile>> build, CancellationToken ct)
    {
        try
        {
            var site = await GeneratorSite.Read(path, ct).ConfigureAwait(false);
            var file = await build(site).ConfigureAwait(false);
            return await GeneratedFilePublisher.Publish(io, site.Directory, file, check, ct).ConfigureAwait(false);
        }
        catch (FormatException ex)
        {
            await io.Error.WriteLineAsync($"Invalid declaration or input: {ex.Message}".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or DecoderFallbackException)
        {
            // WHY: a framework message names a full path, which a transcript does not need; only the fixed messages of the bounded reader are repeated.
            await io.Error.WriteLineAsync((ex is IOException && KnownReadFailures.Contains(ex.Message) ? ex.Message : "A file cannot be read or written.").AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
