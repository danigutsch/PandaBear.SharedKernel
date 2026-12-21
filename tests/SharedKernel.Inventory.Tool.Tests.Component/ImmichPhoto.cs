namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One photograph that is already on the server: its staged file <c>a.jpg</c>, an export report with one record for it and a candidate list that names it.</summary>
/// <param name="Path">The staged file.</param>
/// <param name="Report">The report of the export, <c>r.json</c>.</param>
/// <param name="Candidates">The list of candidate identifiers, which names <c>id-a</c> only.</param>
internal sealed record ImmichPhoto(string Path, string Report, string Candidates)
{
    /// <summary>Stages <c>a.jpg</c>, uploads its checksum to the fake, and writes the report and the candidate list for it.</summary>
    /// <param name="fixture">The fixture whose directories and server hold the files.</param>
    public static ImmichPhoto Uploaded(ImmichFixture fixture)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        var path = ImmichWindowFiles.Uploaded(fixture, "a.jpg", "still-a");
        return new ImmichPhoto(
            path,
            ImmichWindowFiles.Report(fixture.Root, "r.json", ImmichWindowFiles.Record(path, "id-a")),
            ImmichWindowFiles.Candidates(fixture.Root, "id-a"));
    }

    /// <summary>Runs <c>photos verify-window</c> for the photograph.</summary>
    /// <param name="fixture">The fixture that runs the command.</param>
    /// <param name="outputName">The name of the file that lists the verified candidates, inside the fixture root.</param>
    public async Task<(int ExitCode, string Output)> Verify(ImmichFixture fixture, string outputName = "v.txt")
    {
        ArgumentNullException.ThrowIfNull(fixture);
        return await ImmichWindowFiles.Verify(fixture, Candidates, [Report], System.IO.Path.Join(fixture.Root, outputName));
    }
}
