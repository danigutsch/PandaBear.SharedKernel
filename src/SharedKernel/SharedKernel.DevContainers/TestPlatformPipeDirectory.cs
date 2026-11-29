using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.DevContainers;

/// <summary>
/// A short, owner-only directory for the Microsoft.Testing.Platform named pipes of an isolated child. The platform puts
/// its Unix domain sockets under <c>TESTINGPLATFORM_PIPE_DIRECTORY</c>, or under <c>TMPDIR</c> when that is not set, and a
/// socket path longer than <see cref="SocketPathLimit"/> bytes makes the test host fail before any test runs.
/// </summary>
internal sealed class TestPlatformPipeDirectory
{
    /// <summary>The variable that Microsoft.Testing.Platform reads for the directory of its named pipes.</summary>
    public const string Variable = "TESTINGPLATFORM_PIPE_DIRECTORY";

    /// <summary>The longest Unix domain socket path that every supported platform accepts, in bytes.</summary>
    public const int SocketPathLimit = 103;

    /// <summary>
    /// The bytes that a socket name adds to the directory: a separator, the <c>testingplatform.pipe.</c> prefix of the
    /// platform, and room for a 32-character identifier such as a GUID without separators.
    /// </summary>
    public const int SocketNameBytes = 54;

    /// <summary>The parent used when the caller supplies no runtime parent.</summary>
    public const string DefaultParent = "/tmp";

    private const string Prefix = "skp-";
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    // Path.GetRandomFileName always returns 12 characters.
    private static readonly int NameBytes = Prefix.Length + 12;

    private TestPlatformPipeDirectory(string path) => Path = path;

    /// <summary>Gets the absolute path of the directory.</summary>
    public string Path { get; }

    /// <summary>Returns whether the child needs a directory because it does not already set <see cref="Variable"/>.</summary>
    public static bool IsNeeded(ProcessStartInfo child) => !(child.Environment.TryGetValue(Variable, out var value) && value is not null);

    /// <summary>Checks, before anything is created, that a directory under <paramref name="parent"/> leaves room for the socket names.</summary>
    /// <exception cref="ArgumentException">A socket path under <paramref name="parent"/> would exceed <see cref="SocketPathLimit"/> bytes.</exception>
    public static void VerifyLength(string parent)
    {
        var bytes = Encoding.UTF8.GetByteCount(parent) + 1 + NameBytes + SocketNameBytes;
        if (bytes > SocketPathLimit)
        {
            throw new ArgumentException(
                $"A test platform pipe socket under the runtime parent would take {bytes} bytes, more than the {SocketPathLimit}-byte "
                + $"Unix domain socket limit. Use a shorter --runtime-parent, or set {Variable} for the child to a short directory.");
        }
    }

    /// <summary>
    /// Creates a new directory under <paramref name="parent"/> that only the current user can use, and proves that the
    /// user owns it: only the owner may change its mode.
    /// </summary>
    /// <exception cref="InvalidOperationException">The directory existed, was replaced, or is not owned by the current user.</exception>
    /// <exception cref="IOException">The directory could not be created.</exception>
    [UnsupportedOSPlatform("windows")]
    public static TestPlatformPipeDirectory Create(string parent)
    {
        VerifyLength(parent);
        VerifyDirectory(parent);
        var path = System.IO.Path.Combine(parent, Prefix + System.IO.Path.GetRandomFileName());
        if (System.IO.Path.Exists(path))
        {
            throw new InvalidOperationException("The private test platform pipe directory already exists.");
        }

        Directory.CreateDirectory(path, OwnerOnly);
        VerifyDirectory(path);
        try
        {
            File.SetUnixFileMode(path, OwnerOnly);
        }
        catch (UnauthorizedAccessException exception)
        {
            throw new InvalidOperationException("The private test platform pipe directory is not owned by the current user.", exception);
        }

        if (File.GetUnixFileMode(path) != OwnerOnly)
        {
            throw new InvalidOperationException("The private test platform pipe directory is not owner-only.");
        }

        return new TestPlatformPipeDirectory(path);
    }

    /// <summary>Points the child at the directory.</summary>
    public void SetEnvironment(ProcessStartInfo child) => child.Environment[Variable] = Path;

    /// <summary>Deletes the directory and the sockets that the child left in it, unless it was replaced.</summary>
    /// <exception cref="InvalidOperationException">The directory was replaced.</exception>
    /// <exception cref="IOException">The directory could not be deleted.</exception>
    public void Delete()
    {
        if (!Directory.Exists(Path) && !File.Exists(Path))
        {
            return;
        }

        VerifyDirectory(Path);
        Directory.Delete(Path, recursive: true);
    }

    private static void VerifyDirectory(string directory)
    {
        var attributes = File.GetAttributes(directory);
        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
        {
            throw new InvalidOperationException("A private test platform pipe directory was replaced.");
        }
    }
}
