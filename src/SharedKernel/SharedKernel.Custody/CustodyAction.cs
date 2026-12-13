using System.CommandLine;
using System.CommandLine.Invocation;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Custody;

/// <summary>Runs a command's own action inside the custody that the credentials option describes, and reports a refusal without any value.</summary>
internal sealed class CustodyAction : AsynchronousCommandLineAction
{
    private readonly CustodyOptions options;
    private readonly SiteStoreTools tools;
    private readonly CommandLineAction inner;

    /// <summary>Wraps a command's own action.</summary>
    /// <param name="options">The options that were added to the root.</param>
    /// <param name="tools">The programs that read the store.</param>
    /// <param name="inner">The action to run inside the custody.</param>
    internal CustodyAction(CustodyOptions options, SiteStoreTools tools, CommandLineAction inner)
    {
        this.options = options;
        this.tools = tools;
        this.inner = inner;
    }

    /// <inheritdoc />
    public override async Task<int> InvokeAsync(ParseResult parseResult, CancellationToken cancellationToken = default)
    {
        var path = parseResult.GetValue(options.Credentials);
        if (path is null)
        {
            return await Run(parseResult, cancellationToken).ConfigureAwait(false);
        }

        var error = parseResult.InvocationConfiguration.Error;
        CredentialMap map;
        try
        {
            map = await CredentialMap.Read(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (InputFailure.Handles(exception))
        {
            await error.WriteLineAsync("The credentials document cannot be read or is invalid.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var file = parseResult.GetValue(options.Identity);
        var identity = file is null ? default : AgeIdentityRef.Create(file);
        if (file is not null && identity.IsFailure)
        {
            await error.WriteLineAsync("The credentials identity must be the absolute path of an age identity file.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var root = Path.GetDirectoryName(Path.GetFullPath(path))!;
        SitePolicy? policy = null;
        if (map.Policy is { } declared)
        {
            try
            {
                policy = await SitePolicy.Load(declared.ResolveUnder(root), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is CustodyRefusalException or InvalidOperationException)
            {
                await error.WriteLineAsync("REFUSING: The site declaration named by the credentials document cannot be read or is invalid.".AsMemory(), cancellationToken).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }
        }

        var store = new SiteStore(root, file is null ? null : identity.Value, tools) { Policy = policy };
        using var scope = new SiteCustody(map, store, cancellationToken).Enter();
        try
        {
            return await Run(parseResult, cancellationToken).ConfigureAwait(false);
        }
        catch (CustodyRefusalException refusal)
        {
            await error.WriteLineAsync(("REFUSING: " + refusal.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }

    private async Task<int> Run(ParseResult parseResult, CancellationToken cancellationToken)
        => inner is AsynchronousCommandLineAction asynchronous
            ? await asynchronous.InvokeAsync(parseResult, cancellationToken).ConfigureAwait(false)
            : ((SynchronousCommandLineAction)inner).Invoke(parseResult);
}
