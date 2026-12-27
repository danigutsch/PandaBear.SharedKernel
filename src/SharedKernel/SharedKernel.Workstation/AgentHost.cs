using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads a file that names one host which an agent may reach. The host is private, so it is not in the source, and only the owner may read or
/// write the file.
/// </summary>
internal static class AgentHost
{
    private const int MaxLength = 253;
    private const int MaxLabelLength = 63;

    /// <summary>Returns the host in lower case, or <see langword="null"/> when the file is missing or empty.</summary>
    /// <param name="home">The home directory.</param>
    /// <param name="file">The file below it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The file is not private, or it holds anything else than a host. The message does not quote it.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<string?> Read(string home, string file, CancellationToken cancellationToken)
    {
        if (!DeclarationRules.IsRelativePath(file))
        {
            throw new InvalidOperationException("The source must name the file of a host by a path below the home directory.");
        }

        var installed = await HomeWrite.Observe(new HomeDescent(home, RepositoryPath.Parse(file), AllowsGroupWrite: true), cancellationToken).ConfigureAwait(false);
        if (installed is null)
        {
            return null;
        }

        if (installed.Mode is { } mode && mode != HomeFileModes.OwnerOnly)
        {
            throw new InvalidOperationException($"{file} must have the permissions 0600.");
        }

        var host = TemplateText.Decode(installed.Content.Span).TrimEnd('\r', '\n');
        return host.Length == 0 ? null
            : IsHost(host) ? host.ToLowerInvariant()
            : throw new InvalidOperationException($"{file} must hold one exact DNS name with a dot, and nothing else.");
    }

    /// <summary>Reports whether a text is one name. A pattern would let the agent reach more than the one host.</summary>
    private static bool IsHost(string text) =>
        text.Length <= MaxLength
        && text.Contains('.', StringComparison.Ordinal)
        && Uri.CheckHostName(text) == UriHostNameType.Dns
        && text.Split('.').All(static label =>
            label.Length is > 0 and <= MaxLabelLength && label[0] != '-' && label[^1] != '-' && label.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-'));
}
