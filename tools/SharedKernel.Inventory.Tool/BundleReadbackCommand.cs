using System.CommandLine;
using System.Text;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Compares local recovery media with a caller-provided versioned file manifest.</summary>
internal static class BundleReadbackCommand
{
    /// <summary>Creates the read-only bundle verification command.</summary>
    internal static Command Create()
    {
        var archive = new Option<string>("--archive") { Required = true, Description = "Local gzip-compressed tar archive." };
        var manifest = new Option<string>("--manifest") { Required = true, Description = "Local version 1 UTF-8 JSON file manifest." };
        var report = new Option<bool>("--report-members") { Description = "Print member names and comparison verdicts as JSON." };
        var command = new Command("verify-bundle", "Compare a recovery bundle with the expected members and optional SHA-256 digests.") { archive, manifest, report };
        command.SetAction((parsed, token) => Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(archive), parsed.GetRequiredValue(manifest), parsed.GetValue(report), token));
        return command;
    }

    private static async Task<int> Run(InvocationConfiguration invocation, string archive, string manifest, bool report, CancellationToken ct)
    {
        try
        {
            var expected = await ReadManifest(manifest, ct).ConfigureAwait(false);
            using var source = Open(archive);
            var verdicts = await TarBundle.Compare(source, expected, 256L * 1024 * 1024, 8192, ct).ConfigureAwait(false);
            if (report)
            {
                await WriteReport(invocation.Output, verdicts, ct).ConfigureAwait(false);
            }

            return verdicts is not null && verdicts.Values.All(value => value == TarMemberVerdict.Match) ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            await invocation.Error.WriteLineAsync("The archive or manifest could not be verified.".AsMemory(), ct).ConfigureAwait(false);
            return 2;
        }
    }

    private static async Task<Dictionary<string, string?>> ReadManifest(string manifest, CancellationToken ct)
    {
        using var input = Open(manifest);
        var bytes = await BoundedReader.ReadToEnd(input, 4 * 1024 * 1024, ct).ConfigureAwait(false) ?? throw new InvalidDataException();
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 3 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.GetPropertyCount() != 2 || !root.TryGetProperty("version", out var version) ||
            !version.TryGetInt32(out var number) || number != 1 || !root.TryGetProperty("files", out var members) || members.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException();
        }

        return members.EnumerateObject().ToDictionary(member => member.Name, member => member.Value.GetString(), StringComparer.Ordinal);
    }

    private static async Task WriteReport(TextWriter output, IReadOnlyDictionary<string, TarMemberVerdict>? verdicts, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartArray();
            if (verdicts is not null)
            {
                foreach (var (name, verdict) in verdicts)
                {
                    json.WriteStartObject();
                    json.WriteString("name", name);
                    json.WriteString("verdict", verdict switch
                    {
                        TarMemberVerdict.Match => "ok",
                        TarMemberVerdict.Missing => "MISSING",
                        TarMemberVerdict.Changed => "CHANGED",
                        _ => "UNEXPECTED",
                    });
                    json.WriteEndObject();
                }
            }

            json.WriteEndArray();
        }

        await output.WriteLineAsync(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length).AsMemory(), ct).ConfigureAwait(false);
    }

    private static FileStream Open(string path)
    {
        if (!OperatingSystem.IsLinux())
        {
            return File.OpenRead(path);
        }

        Microsoft.Win32.SafeHandles.SafeFileHandle? handle = LinuxRegularFile.OpenRead(path);
        try
        {
            var file = new FileStream(handle, FileAccess.Read);
            handle = null;
            return file;
        }
        finally
        {
            handle?.Dispose();
        }
    }
}
