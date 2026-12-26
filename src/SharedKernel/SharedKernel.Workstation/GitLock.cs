using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// The lock file that Git takes before it writes a configuration. It is a second name of a claim in the recovery directory, so it appears
/// complete, and a run that was stopped can tell its own lock from one of Git.
/// </summary>
internal sealed class GitLock : IDisposable
{
    private const string ClaimPrefix = "claim.";
    private readonly string _lock;
    private readonly string _claim;

    private GitLock(string file, string claim)
    {
        _lock = LockOf(file);
        _claim = claim;
    }

    /// <summary>Takes the lock of a configuration.</summary>
    /// <param name="file">The configuration.</param>
    /// <param name="recovery">The recovery directory, on the same file system.</param>
    /// <param name="cancellationToken">Observed before the lock is taken.</param>
    /// <exception cref="IOException">Another program has the lock, or the file system has no hard links.</exception>
    public static GitLock Take(string file, string recovery, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid().ToString("N");
        var claim = Path.Join(recovery, ClaimPrefix + id);
        SecureFile.WriteAllBytes(claim, Encoding.ASCII.GetBytes(id), overwrite: false, cancellationToken);
        try
        {
            File.CreateHardLink(LockOf(file), claim);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            File.Delete(claim);
            if (Exists(LockOf(file)))
            {
                throw new IOException(HeldMessage(Path.GetFileName(file)), exception);
            }

            throw;
        }

        return new GitLock(file, claim);
    }

    /// <summary>Reports whether a run that was stopped left a claim.</summary>
    public static bool IsAbandoned(string recovery) => Claims(recovery).Length != 0;

    /// <summary>Reports whether another program has the lock.</summary>
    public static bool IsHeldByOther(string file, string recovery)
    {
        var path = LockOf(file);
        return Exists(path) && !Claims(recovery).Any(claim => Names(path, claim));
    }

    /// <summary>Removes the claims that stopped runs left, and the lock when it is theirs. The caller has the lock of the home directory.</summary>
    public static void Tidy(string file, string recovery)
    {
        foreach (var claim in Claims(recovery))
        {
            Release(LockOf(file), claim);
        }
    }

    /// <summary>Returns why a configuration cannot be written while its lock exists.</summary>
    public static string HeldMessage(string name) =>
        $"Git is changing the configuration, or a stopped Git command left {name}.lock. Run the command again when Git has ended, or remove that file yourself.";

    /// <inheritdoc />
    public void Dispose() => Release(_lock, _claim);

    private static string LockOf(string file) => file + ".lock";

    private static bool Exists(string path) => Path.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static string[] Claims(string recovery) => Directory.Exists(recovery) ? Directory.GetFiles(recovery, ClaimPrefix + "*") : [];

    /// <summary>Removes the lock before the claim, so a stop between the two leaves nothing that another program would wait for.</summary>
    private static void Release(string path, string claim)
    {
        if (Names(path, claim))
        {
            File.Delete(path);
        }

        File.Delete(claim);
    }

    /// <summary>Reports whether the lock holds the identifier in the name of a claim. A lock of Git holds a configuration.</summary>
    private static bool Names(string path, string claim)
    {
        var id = Path.GetFileName(claim)[ClaimPrefix.Length..];
        FileInfo file = new(path);
        return file is { Exists: true, LinkTarget: null } && file.Length == id.Length && File.ReadAllText(path) == id;
    }
}
