using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// A Git configuration that is replaced as a whole. An installed one that has a name or an e-mail address of its own is replaced only when
/// the new one still gives the user both.
/// </summary>
/// <param name="git">Reads the configurations.</param>
/// <param name="declaration">The identity and the signing keys.</param>
/// <param name="variables">The variables of the template.</param>
internal sealed class GitTemplateKind(GitProgram git, GitDeclaration declaration, IReadOnlyDictionary<string, string> variables) : IHomeFileKind
{
    /// <summary>The variable that is the signing key of the user.</summary>
    private const string SigningKey = "gitSigningKey";

    private const string IdentityKeys = @"^user\.(name|email)$";

    /// <inheritdoc />
    public async Task<ReadOnlyMemory<byte>> Render(HomeFileContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        Dictionary<string, string> values = new(variables, StringComparer.Ordinal);
        if (GitDeclaration.SigningKey(declaration.SigningKeys, context.Home) is { } key)
        {
            values.TryAdd(SigningKey, key);
        }

        ReadOnlyMemory<byte> content = TemplateText.Render(context.Source.Span, values);
        var inline = await Identity(content, "Git cannot read the rendered template.", cancellationToken).ConfigureAwait(false);
        if (context.Installed is not { } installed || installed.Span.SequenceEqual(content.Span))
        {
            return content;
        }

        var lost = await Identity(installed[GitText.MarkLength(installed.Span)..], "Git cannot read the installed configuration. Correct it first.", cancellationToken).ConfigureAwait(false);
        return lost.Except(inline).Any() && !await HasIdentity(context, content, cancellationToken).ConfigureAwait(false)
            ? throw new InvalidOperationException(
                "The installed configuration has a name or an e-mail address that the new one would lose, so it was kept. Put both into the file of git.identity, which the template must include, or remove them.")
            : content;
    }

    /// <summary>Reports whether include paths name a file below the home directory.</summary>
    /// <param name="includes">The paths as Git prints them.</param>
    /// <param name="file">The file below the home directory.</param>
    /// <param name="home">The home directory.</param>
    /// <param name="directory">The directory of the configuration, which relative paths start from.</param>
    public static bool Includes(IEnumerable<string> includes, string file, string home, string directory)
    {
        var path = RepositoryPath.Parse(file).ResolveUnder(home);
        return includes.Any(include => Path.GetFullPath(include.StartsWith("~/", StringComparison.Ordinal) ? Path.Join(home, include[2..]) : include, directory) == path);
    }

    private async Task<string[]> Identity(ReadOnlyMemory<byte> text, string problem, CancellationToken cancellationToken) =>
        await git.Ask(null, text, ["--get-regexp", IdentityKeys], cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException(problem);

    /// <summary>Reports whether the new configuration includes the declared identity, and the identity has a name and an address.</summary>
    private async Task<bool> HasIdentity(HomeFileContext context, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (declaration.Identity is not { } identity)
        {
            return false;
        }

        var target = RepositoryPath.Parse(context.File.Target).ResolveUnder(context.Home);
        var includes = await git.Ask(null, content, ["--get-all", "include.path"], cancellationToken).ConfigureAwait(false) ?? [];
        var path = RepositoryPath.Parse(identity).ResolveUnder(context.Home);
        if (!Includes(includes, identity, context.Home, Path.GetDirectoryName(target)!) || !File.Exists(path))
        {
            return false;
        }

        var entries = await git.Ask(path, default, ["--no-includes", "--name-only", "--get-regexp", IdentityKeys], cancellationToken).ConfigureAwait(false) ?? [];
        return entries.Contains("user.name") && entries.Contains("user.email");
    }
}
