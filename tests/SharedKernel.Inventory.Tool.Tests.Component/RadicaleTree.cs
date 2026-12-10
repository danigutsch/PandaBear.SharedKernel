using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A restored Radicale collections tree in a temporary directory, built by hand in the documented on-disk layout, and a way to verify it.</summary>
internal sealed class RadicaleTree : IDisposable
{
    /// <summary>The UID of the canary event.</summary>
    internal const string Canary = "restore-canary";

    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the restored collection root.</summary>
    internal string Root => Path.Join(directory.Path, "collection-root");

    /// <summary>Creates a tree with one shared collection that holds the canary and one more event.</summary>
    internal static RadicaleTree Healthy()
    {
        var tree = new RadicaleTree();
        tree.Collection("shared/family", "{\"tag\": \"VCALENDAR\", \"D:displayname\": \"Family\"}");
        tree.Item("shared/family", "canary.ics", Event(Canary));
        tree.Item("shared/family", "second.ics", Event("second-event"));
        return tree;
    }

    /// <summary>Builds a calendar object around one event.</summary>
    /// <param name="uid">The UID line, written as is after <c>UID:</c>.</param>
    /// <param name="newline">The line ending.</param>
    internal static string Event(string uid, string newline = "\r\n")
        => string.Join(newline, "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//example.test//test//EN", "BEGIN:VEVENT", $"UID:{uid}", "DTSTAMP:20260101T000000Z", "DTSTART:20260101T000000Z", "SUMMARY:x", "END:VEVENT", "END:VCALENDAR") + newline;

    /// <summary>Creates a collection directory with its properties file.</summary>
    /// <param name="relative">The path of the collection under the root.</param>
    /// <param name="props">The text of the properties file.</param>
    internal void Collection(string relative, string props)
    {
        Directory.CreateDirectory(Path.Join(Root, relative));
        File.WriteAllText(Path.Join(Root, relative, ".Radicale.props"), props);
    }

    /// <summary>Writes a file in a collection.</summary>
    /// <param name="relative">The path of the collection under the root.</param>
    /// <param name="name">The file name.</param>
    /// <param name="content">The text.</param>
    internal void Item(string relative, string name, string content)
    {
        Directory.CreateDirectory(Path.Join(Root, relative));
        File.WriteAllText(Path.Join(Root, relative, name), content, new UTF8Encoding(false));
    }

    /// <summary>Writes a file in a collection from bytes.</summary>
    /// <param name="relative">The path of the collection under the root.</param>
    /// <param name="name">The file name.</param>
    /// <param name="content">The bytes.</param>
    internal void Bytes(string relative, string name, byte[] content) => File.WriteAllBytes(Path.Join(Root, relative, name), content);

    /// <summary>Replaces the content of a file under the root.</summary>
    /// <param name="relative">The path of the file under the root.</param>
    /// <param name="content">The bytes.</param>
    internal void Write(string relative, byte[] content) => File.WriteAllBytes(Path.Join(Root, relative), content);

    /// <summary>Replaces the content of a file under the root.</summary>
    /// <param name="relative">The path of the file under the root.</param>
    /// <param name="content">The text.</param>
    internal void Write(string relative, string content) => File.WriteAllText(Path.Join(Root, relative), content);

    /// <summary>Writes a file in a directory that lies outside the root.</summary>
    /// <param name="directoryPath">The directory.</param>
    /// <param name="name">The file name.</param>
    /// <param name="content">The text.</param>
    internal static void Link(string directoryPath, string name, string content) => File.WriteAllText(Path.Join(directoryPath, name), content);

    /// <summary>Gets the path of something under the temporary directory.</summary>
    /// <param name="name">The relative name.</param>
    internal string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Verifies the tree.</summary>
    /// <param name="canary">The canary UID.</param>
    /// <param name="expect">The expected collections.</param>
    internal async Task<(int ExitCode, string Output, string Error)> Verify(string canary = Canary, params string[] expect)
        => await VerifyRoot(Root, canary, expect);

    /// <summary>Verifies the tree with declared link names.</summary>
    /// <param name="links">The declared link names.</param>
    /// <param name="canary">The canary UID.</param>
    /// <param name="expect">The expected collections.</param>
    internal async Task<(int ExitCode, string Output, string Error)> VerifyWithLinks(string[] links, string canary = Canary, params string[] expect)
        => await InventoryCommandHarness.Invoke(["radicale", "verify-restore", "--root", Root, "--canary-uid", canary, .. expect.SelectMany(static e => new[] { "--expect", e }), .. links.SelectMany(static l => new[] { "--link-name", l })]);

    /// <summary>Verifies another root with the same checks.</summary>
    /// <param name="root">The root.</param>
    /// <param name="canary">The canary UID.</param>
    /// <param name="expect">The expected collections.</param>
    internal async Task<(int ExitCode, string Output, string Error)> VerifyRoot(string root, string canary, params string[] expect)
    {
        var run = await InventoryCommandHarness.Invoke(["radicale", "verify-restore", "--root", root, "--canary-uid", canary, .. expect.SelectMany(static e => new[] { "--expect", e })]);
        run.Output.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        run.Error.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return run;
    }

    /// <inheritdoc/>
    public void Dispose() => directory.Dispose();
}
