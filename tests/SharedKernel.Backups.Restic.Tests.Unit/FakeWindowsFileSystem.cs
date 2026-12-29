namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A drive in memory with the usual access rules below <c>Program Files</c>.</summary>
internal sealed class FakeWindowsFileSystem : IWindowsFileSystem
{
    /// <summary>The protected directory.</summary>
    public const string Directory = @"C:\Program Files\Example";
    /// <summary>Access rules by which only administrators can change an object.</summary>
    public static readonly AccessList Protected = new(AccessList.Administrators, true, [new AccessRule(AccessList.Administrators, 0x001f01ff, true)]);
    /// <summary>Access rules by which every account can read an object and only administrators can change it.</summary>
    public static readonly AccessList Readable = Protected with { Rules = [.. Protected.Rules!, new AccessRule("S-1-5-32-545", 0x001200a9, true)] };
    /// <summary>Access rules by which only the example account has access.</summary>
    public static readonly AccessList Private = new(WindowsTaskScenario.Sid, true, [new AccessRule(WindowsTaskScenario.Sid, 0x001f01ff, true)]);

    /// <summary>Gets the access rules of the directories.</summary>
    public Dictionary<string, AccessList> Directories { get; } = new(StringComparer.Ordinal)
    {
        [@"C:\"] = Protected with { Owner = AccessList.TrustedInstaller, Protected = false },
        [@"C:\Program Files"] = Protected with { Owner = AccessList.TrustedInstaller },
    };

    /// <summary>Gets the content and the access rules of the files.</summary>
    public Dictionary<string, (byte[] Content, AccessList Access)> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the access rules that a new directory has in spite of the request.</summary>
    public AccessList? CreatedAccess { get; set; }

    /// <summary>Gets the last opened stream.</summary>
    public Stream? Opened { get; private set; }

    /// <inheritdoc />
    public bool DirectoryExists(string path) => Directories.ContainsKey(path);

    /// <inheritdoc />
    public AccessList DirectoryAccess(string path) => Directories[path];

    /// <inheritdoc />
    public void CreateDirectory(string path, bool isPrivate) => Directories[path] = CreatedAccess ?? (isPrivate ? Protected : Readable);

    /// <inheritdoc />
    public Stream? Open(string path, out AccessList? access)
    {
        var isFound = Files.TryGetValue(path, out var file);
        access = file.Access;
        Opened = isFound ? new MemoryStream(file.Content, writable: false) : null;
        return Opened;
    }

    /// <inheritdoc />
    public void Write(string path, ReadOnlySpan<byte> content) => Files[path] = (content.ToArray(), Protected);

    /// <summary>Gets the accounts that can read the created files.</summary>
    public Dictionary<string, string> Readers { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Stream Create(string path, string reader)
    {
        Readers[path] = reader;
        return new MemoryStream();
    }

    /// <inheritdoc />
    public void Prune(string directory, string pattern, int keep) => Pruned.Add((directory, pattern, keep));

    /// <summary>Gets the pruned directories with their pattern and how many files they keep.</summary>
    public List<(string Directory, string Pattern, int Keep)> Pruned { get; } = [];

    /// <inheritdoc />
    public bool IsOnFixedDrive(string path) => path[0] == 'C';
}
