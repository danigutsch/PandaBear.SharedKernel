using SharedKernel.Secrets;

namespace SharedKernel.Custody;

/// <summary>Reads the ciphertext of a file of the site store at a git revision, with a clean git environment.</summary>
internal static class StoreGit
{
    private static Dictionary<string, string> CleanEnvironment() => new(StringComparer.Ordinal)
    {
        ["GIT_CONFIG_NOSYSTEM"] = "1",
        ["GIT_CONFIG_GLOBAL"] = "/dev/null",
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GIT_OPTIONAL_LOCKS"] = "0",
    };

    /// <summary>Returns the bytes of a file at a revision, or <see langword="null"/> when the revision has no such file.</summary>
    /// <param name="tools">The programs to run.</param>
    /// <param name="root">The store directory, which is inside the repository.</param>
    /// <param name="file">The path of the file relative to <paramref name="root"/>.</param>
    /// <param name="revision">The revision.</param>
    /// <param name="maxBytes">The largest ciphertext that is accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="CustodyRefusalException">git is missing or fails, or the file is too large.</exception>
    internal static async Task<SecretBytes?> ReadFile(SiteStoreTools tools, string root, string file, string revision, int maxBytes, CancellationToken ct)
    {
        var git = tools.FindGit() ?? throw new CustodyRefusalException("git was not found on the path.");
        var path = "./" + file;
        using (var listing = await Run(tools, git, root, ["ls-tree", "-z", revision, "--", path], ct).ConfigureAwait(false))
        {
            if (!listing.StandardOutput.RevealUtf8().Contains(" blob ", StringComparison.Ordinal))
            {
                return null;
            }
        }

        var cipher = await Run(tools, git, root, ["show", $"{revision}:{path}"], ct).ConfigureAwait(false);
        if (cipher.StandardOutput.Length > maxBytes)
        {
            cipher.Dispose();
            throw new CustodyRefusalException("An encrypted file exceeds the supported size.");
        }

        return cipher.StandardOutput;
    }

    private static async Task<ToolResult> Run(SiteStoreTools tools, string git, string root, string[] arguments, CancellationToken ct)
    {
        ToolResult result;
        try
        {
            result = await tools.Runner.Run(new ToolRequest(git, ["-C", root, .. arguments], CleanEnvironment(), default, root), ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new CustodyRefusalException("git could not run.");
        }

        if (result.ExitCode == 0)
        {
            return result;
        }

        result.Dispose();
        throw new CustodyRefusalException("git could not read the revision.");
    }
}
