using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>The release bodies and the consumer manifest of the installation tests: a raw executable, an archive member and a tree.</summary>
internal static class PinnedAssetManifest
{
    /// <summary>The bytes of the executable that is published as it is.</summary>
    public static readonly byte[] RawTool = Encoding.UTF8.GetBytes("raw tool");

    /// <summary>The compressed archive that holds an executable beside a README.</summary>
    public static readonly byte[] MemberArchive = TarFixture.Gzip(new("tool-2.0/README.md", "readme"), new("tool-2.0/tool", "member tool", Executable: true));

    /// <summary>The compressed archive that is installed as a directory without its top-level folder.</summary>
    public static readonly byte[] TreeArchive = TarFixture.Gzip(new("theme-3.0/run.sh", "#!/bin/sh", Executable: true), new("theme-3.0/lib/theme.txt", "theme"));

    /// <summary>The pin of the bytes of <see cref="TreeArchive"/>.</summary>
    public static string TreeArchiveSha256 => Convert.ToHexString(SHA256.HashData(TreeArchive));

    /// <summary>Builds the manifest, computing the tree pin from a reference extraction.</summary>
    public static async Task<PinnedAsset[]> Create(CancellationToken ct)
    {
        using var expected = new TemporaryDirectory();
        var tree = Path.Combine(expected.Path, "tree");
        using var archive = new MemoryStream(TreeArchive, writable: false);
        using var tar = new GZipStream(archive, CompressionMode.Decompress);
        await TarContent.Extract(tar, tree, new TarExtraction(1024, 8) { StripComponents = 1 }, ct);
        return
        [
            new(".local/bin/raw", new("https://releases.test/raw"), Convert.ToHexString(SHA256.HashData(RawTool)), Convert.ToHexString(SHA256.HashData(RawTool))),
            new(".local/bin/member", new("https://releases.test/member.tar.gz"), Convert.ToHexString(SHA256.HashData(MemberArchive)),
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("member tool"))), Member: "tool-2.0/tool"),
            new(".local/share/theme", new("https://releases.test/theme.tar.gz"), TreeArchiveSha256, await FileTree.Digest(tree, ct), StripComponents: 1),
        ];
    }
}
