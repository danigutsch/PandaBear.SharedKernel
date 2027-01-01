using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// The global Git configuration of the user, with managed includes. The declared defaults come first, so every setting of the user wins over
/// them. The managed credential helper comes last. The identity comes before the settings of the user, except for a name and an address at the
/// start of the file, which it replaces once it exists.
/// </summary>
/// <param name="git">Reads the configuration.</param>
/// <param name="declaration">The included files.</param>
/// <param name="note">Receives what the user should know.</param>
internal sealed class GitHomeKind(GitProgram git, GitDeclaration declaration, Action<string> note) : IHomeFileKind
{
    private const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>The longest that all questions to Git may take together.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    private readonly GitIncludes _includes = new(git);

    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (OperatingSystem.IsWindows())
        {
            // WHY: Git for Windows has a configuration of its installation, which decides about helpers and is not read here.
            throw new InvalidOperationException("The kind git-home needs Linux or macOS. Use git-include or git-template on Windows.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Limit);
        try
        {
            return await Merge(context, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("Git took longer than a minute to read the installed configuration.");
        }
    }

    private async Task<ReadOnlyMemory<byte>> Merge(HomeFileContext context, CancellationToken ct)
    {
        // WHY: An error in the defaults would stop every Git command of the user, also those that repair it.
        if (await git.List(context.Source, ct).ConfigureAwait(false) is null)
        {
            throw new InvalidOperationException($"Git cannot read the source {context.File.Source}.");
        }

        var original = context.Installed is { } installed ? installed.ToArray() : [];
        var mark = GitText.MarkLength(original);
        var body = original[mark..];
        body = await _includes.Without(body, declaration.Defaults!, ct).ConfigureAwait(false);
        var global = RepositoryPath.Parse(context.File.Target).ResolveUnder(context.Home);
        List<(GitCredentialDeclaration Credential, GitHelperPlacement Placement)> helpers = [];
        foreach (var credential in declaration.Credentials)
        {
            body = await _includes.Without(body, credential.Helper, ct).ConfigureAwait(false);
            body = await _includes.Without(body, credential.Reset, ct).ConfigureAwait(false);
            var order = new GitHelperOrder(git, credential, declaration.CredentialFiles, note);
            helpers.Add((credential, await order.Decide(global, ct).ConfigureAwait(false)));
        }

        if (!await IncludesIdentity(body, global, ct).ConfigureAwait(false))
        {
            body = GitText.IncludeIdentity(body, GitIncludes.Directive(declaration.Identity!), declaration.SigningKeys);
        }

        foreach (var (credential, placement) in helpers)
        {
            if (placement == GitHelperPlacement.AfterUser)
            {
                body = await _includes.Append(body, credential.Reset, ct).ConfigureAwait(false);
            }

            if (placement != GitHelperPlacement.None)
            {
                body = await _includes.Append(body, credential.Helper, ct).ConfigureAwait(false);
            }
        }

        byte[] resets =
        [
            .. helpers.Where(static helper => helper.Placement == GitHelperPlacement.BeforeUser).SelectMany(static helper => GitIncludes.Directive(helper.Credential.Reset)),
        ];
        byte[] result = [.. original.AsSpan(0, mark), .. GitIncludes.Directive(declaration.Defaults!), .. resets, .. body];
        await RequireReadable(result.AsMemory(mark), ct).ConfigureAwait(false);
        return result;
    }

    private async Task<bool> IncludesIdentity(byte[] body, string global, CancellationToken ct)
    {
        var includes = await git.Ask(null, body, ["--get-all", "include.path"], ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException("Git cannot read the installed configuration. Correct it first.");
        return GitTemplateKind.Includes(includes, declaration.Identity!, git.Home, Path.GetDirectoryName(global)!);
    }

    private async Task RequireReadable(ReadOnlyMemory<byte> result, CancellationToken ct)
    {
        if (result.Length > MaxBytes)
        {
            throw new InvalidOperationException("The configuration would be larger than 2 MiB.");
        }

        if (await git.List(result, ct).ConfigureAwait(false) is null)
        {
            throw new InvalidOperationException("Git cannot read the merged configuration, so the installed one was kept.");
        }
    }
}
