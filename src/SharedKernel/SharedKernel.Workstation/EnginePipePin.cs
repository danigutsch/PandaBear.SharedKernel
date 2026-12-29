using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// The key of the SSH server in <c>.ssh/known_hosts</c>, as the helper of the pipe reads the file. The helper takes the key of the first line that
/// has the plain name, whatever its marker is, does not find a hashed name, and <b>accepts every server without such a line</b>. See <c>HostKey</c> in
/// https://github.com/containers/gvisor-tap-vsock/blob/main/pkg/sshclient/bastion.go.
/// </summary>
/// <param name="home">The home directory of the account.</param>
/// <param name="name">The server as the file names it.</param>
/// <param name="host">The host.</param>
internal sealed class EnginePipePin(string home, string name, IEnginePipeHost host)
{
    // WHY: The scanner of the helper stops at a longer line without an error, and then finds no key.
    private const int MaxLineLength = (64 * 1024) - 1;

    private static readonly RepositoryPath Target = RepositoryPath.Parse(".ssh/known_hosts");

    /// <summary>Reports whether the helper finds a key of the server, which then is the given one.</summary>
    /// <param name="key">The key as <c>&lt;type&gt; &lt;Base64&gt;</c>.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <exception cref="InvalidOperationException">The file pins another key, revokes this one, or can be changed by another account.</exception>
    public async Task<bool> IsPinned(string key, CancellationToken cancellationToken)
    {
        var (_, _, isPinned) = await Read(key, cancellationToken).ConfigureAwait(false);
        return isPinned;
    }

    /// <summary>Adds the key at the end of the file, unless the file changed meanwhile.</summary>
    /// <param name="key">The key as <c>&lt;type&gt; &lt;Base64&gt;</c>.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="InvalidOperationException">The file pins another key, revokes this one, or changed.</exception>
    public async Task Add(string key, CancellationToken cancellationToken)
    {
        host.EnsureDirectory(Path.Join(home, ".ssh"));
        var (file, text, isPinned) = await Read(key, cancellationToken).ConfigureAwait(false);
        if (isPinned)
        {
            return;
        }

        var added = Encoding.ASCII.GetBytes($"{(text.Length == 0 || text[^1] == '\n' ? string.Empty : "\n")}{name} {key}\n");
        ReadOnlyMemory<byte> content = (byte[])[.. file?.Content.ToArray() ?? [], .. added];
        await new HomeWrite(Descent, file, content, HomeFileAccess.OwnerOnly).Apply(cancellationToken).ConfigureAwait(false);
        if (!await IsPinned(key, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException($"{Target.Value} did not keep the key of {name}.");
        }
    }

    private HomeDescent Descent => new(home, Target, AllowsGroupWrite: false);

    private async Task<(InstalledFile? File, string Text, bool IsPinned)> Read(string key, CancellationToken cancellationToken)
    {
        host.RequireTrusted(Target.ResolveUnder(home));
        var file = await HomeWrite.Observe(Descent, cancellationToken).ConfigureAwait(false);

        // WHY: Latin-1 keeps one character for each byte, so the length of a line is the one that the helper sees.
        var text = file is null ? string.Empty : Encoding.Latin1.GetString(file.Content.Span);
        var isPinned = Matches(text, key);
        return KnownHosts.Refusal($"{text}\n{name} {key}", name) is { } refusal ? throw new InvalidOperationException(refusal) : (file, text, isPinned);
    }

    private bool Matches(string text, string key)
    {
        foreach (var line in text.Split('\n'))
        {
            if (line.Length >= MaxLineLength)
            {
                throw new InvalidOperationException($"{Target.Value} has a line of more than 64 KiB, after which the pipe finds no key. Remove that line.");
            }

            var words = line.Split([' ', '\t', '\r', '\v', '\f'], StringSplitOptions.RemoveEmptyEntries);
            var entry = words is [['@', ..], ..] ? words[1..] : words;
            if (entry is not [not ['#', ..], ..] || !entry[0].Split(',').Contains(name, StringComparer.Ordinal))
            {
                continue;
            }

            // WHY: Versions of the parser of the helper skip an entry with more words, and then another line, or none, counts.
            return entry.Length == words.Length && words is { Length: >= 3 and <= 5 } && $"{words[1]} {words[2]}" == key
                ? true
                : throw new InvalidOperationException(
                    $"The first line of {Target.Value} for {name} does not have the ECDSA key that the server has now, and the pipe uses only that line. Check why, and remove or move the line.");
        }

        return false;
    }
}
