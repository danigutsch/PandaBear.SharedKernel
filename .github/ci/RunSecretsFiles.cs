#:property PublishAot=false

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;

string manifest = Directory.EnumerateFiles(Path.GetFullPath(args.Single()), "candidate.json", SearchOption.AllDirectories).Single();
using var metadata = JsonDocument.Parse(File.ReadAllBytes(manifest));
string version = metadata.RootElement.GetProperty("packageVersion").GetString()!;
string archive = $"PandaBear.SharedKernel.Secrets.{version}.nupkg";
if (!metadata.RootElement.GetProperty("packageSha256").TryGetProperty(archive, out var expected))
{
    Console.WriteLine($"Skipping {archive} because this candidate does not include it.");
    return 0;
}

string feed = Path.GetDirectoryName(manifest)!;
string package = Path.Join(feed, archive);
using var contents = File.OpenRead(package);
if (!string.Equals(Convert.ToHexString(SHA256.HashData(contents)), expected.GetString(), StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidDataException("The Secrets archive does not match the candidate manifest.");
}

string directory = Directory.CreateTempSubdirectory("packed-secrets-consumer-").FullName;
try
{
    File.Copy("global.json", Path.Join(directory, "global.json"));
    foreach (string file in new[] { "VerifySecretsFiles.cs", "NuGet.Config" })
    {
        File.Copy(Path.Join(".github", "ci", "packed-secrets", file), Path.Join(directory, file));
    }

    var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = directory };
    start.Environment["SecretsCandidateVersion"] = version;
    start.Environment["SecretsCandidateFeed"] = feed;
    start.Environment["NUGET_PACKAGES"] = Path.Join(directory, "packages");
    foreach (string argument in new[] { "run", "--file", "VerifySecretsFiles.cs", "--", package })
    {
        start.ArgumentList.Add(argument);
    }

    using var child = Process.Start(start)!;
    await child.WaitForExitAsync().ConfigureAwait(false);
    return child.ExitCode;
}
finally
{
    Directory.Delete(directory, recursive: true);
}
