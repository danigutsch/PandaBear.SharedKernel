using System.IO.Compression;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A directory that a Jellyfin backup archive was restored into, with archives built in the shape that Jellyfin writes, and a way to verify it.</summary>
internal sealed class JellyfinBackup : IDisposable
{
    /// <summary>The server version that the stack pins.</summary>
    public const string Pinned = "10.11.11";

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the restored directory.</summary>
    public string Root => directory.Path;

    /// <summary>Creates a directory that holds one whole archive with the defaults of <see cref="Write(string, string, bool, int, string?, bool)"/>.</summary>
    public static JellyfinBackup WithWholeArchive()
    {
        var backup = new JellyfinBackup();
        backup.Write();
        return backup;
    }

    /// <summary>Creates a directory that holds a whole archive in which one byte of the account list was flipped after it was written.</summary>
    public static JellyfinBackup WithMemberBytesChanged()
    {
        var backup = new JellyfinBackup();
        var path = backup.Write();
        var bytes = File.ReadAllBytes(path);
        var at = Encoding.UTF8.GetString(bytes).IndexOf("person0", StringComparison.Ordinal);
        bytes[at + 6] ^= 0x01;
        File.WriteAllBytes(path, bytes);
        return backup;
    }

    /// <summary>Creates a directory that holds a whole archive whose central directory was damaged after it was written.</summary>
    public static JellyfinBackup WithDamagedCentralDirectory()
    {
        var backup = new JellyfinBackup();
        var path = backup.Write();
        var bytes = File.ReadAllBytes(path);
        bytes[^12] ^= 0xFF;
        File.WriteAllBytes(path, bytes);
        return backup;
    }

    /// <summary>Creates a directory that holds a whole archive that lost its last 40 bytes.</summary>
    public static JellyfinBackup WithoutItsTail()
    {
        var backup = new JellyfinBackup();
        var path = backup.Write();
        var bytes = File.ReadAllBytes(path);
        File.WriteAllBytes(path, bytes.AsMemory(0, bytes.Length - 40).ToArray());
        return backup;
    }

    /// <summary>Writes an archive whose members are stored without compression, so that one flipped byte changes exactly one member.</summary>
    /// <param name="name">The file name under the directory.</param>
    /// <param name="version">The server version in the manifest.</param>
    /// <param name="database">Whether the manifest says that the database was backed up.</param>
    /// <param name="users">The number of accounts.</param>
    /// <param name="omit">A member to leave out.</param>
    /// <param name="pascal">Whether the manifest uses PascalCase keys.</param>
    public string Write(string name = "jellyfin-backup-20260831024500.zip", string version = Pinned, bool database = true, int users = 2, string? omit = null, bool pascal = false)
    {
        var path = Path.Join(Root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var flag = database ? "true" : "false";
        var manifest = pascal
            ? "{\"ServerVersion\":\"" + version + "\",\"DateCreated\":\"2026-08-31T02:45:00+02:00\",\"Options\":{\"Database\":" + flag + "}}"
            : "{\"serverVersion\":\"" + version + "\",\"dateCreated\":\"2026-08-31T02:45:00+02:00\",\"options\":{\"database\":" + flag + ",\"metadata\":false}}";
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        Add(zip, "manifest.json", manifest, omit);
        Add(zip, "Database/Users.json", "[" + string.Join(',', Enumerable.Range(0, users).Select(static n => $$"""{"Username":"person{{n}}"}""")) + "]", omit);
        return path;
    }

    /// <summary>Writes an archive with exact member contents.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="members">The member names and contents.</param>
    public void Write(string name, params (string Member, string Content)[] members)
    {
        using var stream = File.Create(Path.Join(Root, name));
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (member, content) in members)
        {
            Add(zip, member, content, null);
        }
    }

    /// <summary>Verifies the directory.</summary>
    /// <param name="minimum">The fewest accounts.</param>
    /// <param name="deployed">The pinned version, or <see langword="null"/>.</param>
    public async Task<ScreenedRun> Verify(int minimum = 1, string? deployed = Pinned)
    {
        string[] args = ["jellyfin", "restore", "verify", "--directory", Root, "--min-users", minimum.ToString(System.Globalization.CultureInfo.InvariantCulture)];
        var run = await InventoryCommandHarness.Invoke(deployed is null ? args : [.. args, "--deployed-version", deployed]);
        return new ScreenedRun(run.ExitCode, run.Output, run.Error, new Screening([run.Output + run.Error], [Root]));
    }

    /// <inheritdoc/>
    public void Dispose() => directory.Dispose();

    private static void Add(ZipArchive zip, string member, string content, string? omit)
    {
        if (omit == member)
        {
            return;
        }

        using var entry = zip.CreateEntry(member, CompressionLevel.NoCompression).Open();
        entry.Write(Encoding.UTF8.GetBytes(content));
    }
}
