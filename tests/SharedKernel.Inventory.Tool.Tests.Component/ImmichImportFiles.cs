namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the synthetic camera folder that the import tests share and runs <c>photos import</c> against it.</summary>
internal static class ImmichImportFiles
{
    /// <summary>Writes a nested folder of media, a non-media file and an ignored directory, and returns the media files' contents by relative path.</summary>
    internal static Dictionary<string, string> Camera(ImmichFixture f)
    {
        var media = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DCIM/100/IMG_0001.JPG"] = "synthetic-photo-one",
            ["DCIM/100/deep/er/IMG_0002.png"] = "synthetic-photo-two",
            ["DCIM/101/MOV_0003.mov"] = "synthetic-video-three"
        };
        foreach (var (relative, content) in media)
        {
            ImmichSourceFiles.Write(f.Source, relative, content);
        }

        ImmichSourceFiles.Write(f.Source, "DCIM/100/notes.txt", "not media");
        ImmichSourceFiles.Write(f.Source, "DCIM/100/@eaDir/IMG_0001.JPG/thumb.jpg", "nas thumbnail");
        return media;
    }

    /// <summary>Gives the instance its administrator, as the admin commands would have.</summary>
    internal static void Seed(ImmichFixture f) => f.Server.SeedAdministrator(ImmichFixture.AdminEmail, FakeImmich.Password, "Site Admin");

    /// <summary>Runs <c>photos import</c> with the default declaration unless another is given; the fixture's stop source interrupts it.</summary>
    internal static async Task<(int ExitCode, string Output)> Import(ImmichFixture f, bool execute, string? declaration = null)
    {
        List<string> arguments = ["photos", "import", "--site", "{site}", "--source", f.Source];
        if (execute)
        {
            arguments.Add("--execute");
        }

        return await f.RunWith(declaration ?? ImmichFixture.Declaration, [.. arguments], f.Stop.Token);
    }
}
