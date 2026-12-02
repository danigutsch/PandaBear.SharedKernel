#:package PandaBear.SharedKernel.Secrets@[$(SecretsCandidateVersion)]
#:property PublishAot=false

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;
using SharedKernel.Secrets;

using var archive = ZipFile.OpenRead(args.Single());
string library = typeof(SecretsRepository).Assembly.Location;
using var loaded = File.OpenRead(library);
var digest = SHA256.HashData(loaded);
Require(archive.Entries.Any(entry =>
{
    if (!entry.FullName.StartsWith("lib/", StringComparison.Ordinal) || entry.Name != Path.GetFileName(library))
    {
        return false;
    }

    using var packed = entry.Open();
    return SHA256.HashData(packed).AsSpan().SequenceEqual(digest);
}), "The loaded Secrets library differs from the verified candidate package.");

string root = Directory.CreateTempSubdirectory("packed-secrets-").FullName;
try
{
    var secrets = new SecretsRepository(root, new SecretsPrograms
    {
        Runner = new SystemToolRunner(),
        ExecutableResolver = PathExecutableResolver.Default,
        Age = () => throw new InvalidOperationException("A move must not run age."),
        Sops = () => throw new InvalidOperationException("A move must not run SOPS."),
    });
    // A public, synthetic age 1.2.1 ciphertext. Neither moving it nor editing policy requires the decrypting identity.
    byte[] ciphertext = Encoding.ASCII.GetBytes("""
        -----BEGIN AGE ENCRYPTED FILE-----
        YWdlLWVuY3J5cHRpb24ub3JnL3YxCi0+IFgyNTUxOSBJTG1Hc3NVcCs4UHEvdGxF
        eUE4NHhxLzVjVXVOU1QzamdhY2ptNVFBdlEwCkFKNlVadVR6VVY4WDEvczU3cmtO
        M012RUxkUThkQm9ZbWhOYlJzZ3NaU3MKLS0tIHBDUm9wU3NxZDVpQ2l5b29LTE8y
        UkR0aXpZYkhFZm1VaGZpb1BJTW9BaUUKBiHSHIsJHOXhp/jkgGvbnncOax1zFfkR
        xGoZ7umhgeBY8HT4ROqt9GZ0JffBTyG925Eso8MbEC1dNlhC2EbdXxMl
        -----END AGE ENCRYPTED FILE-----
        """);
    string source = Path.Join(root, "before.age");
    string destination = Path.Join(root, "after.age");
    File.WriteAllBytes(source, ciphertext);
    var move = await secrets.MoveFile("before.age", "after.age", CancellationToken.None);
    Require(move.IsSuccess, $"The ciphertext move failed: {move.ErrorDetails?.Detail}");
    Require(!File.Exists(source) && File.ReadAllBytes(destination).AsSpan().SequenceEqual(ciphertext), "Moving the ciphertext failed to preserve its bytes.");

    const string policy = """{"version":1,"creationRules":[]}""";
    const string updated = """
        {"version":1,"creationRules":[{"pathRegex":"^vault/","minimumRecipients":1,
        "recipients":["age1s6ljywnmxkxndew9qztcjgfa3lsqfwe0rec66a9jjugzuxaagg3sgumkyf"]}]}
        """;
    string config = Directory.CreateDirectory(Path.Join(root, ".config")).FullName;
    string policyPath = Path.Join(root, SecretsConfigurationFile.RelativePath);
    string alternate = Path.Join(root, "other-config");
    File.WriteAllText(policyPath, policy);
    Directory.Move(config, alternate);
    Directory.Move(alternate, config);
    var save = await secrets.EditCreationRules(_ =>
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                Directory.Move(config, alternate);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The same rename succeeded before review. The live handle now denies delete sharing.
            }
            Require(!Directory.Exists(alternate), "Windows allowed the reviewed directory to be renamed.");
        }
        return updated;
    }, CancellationToken.None);
    Require(save.IsSuccess, $"The confirmed policy edit failed: {save.ErrorDetails?.Detail}");
    Require(File.ReadAllText(policyPath) == updated, "The confirmed policy edit did not save the requested text.");
    var conflict = await secrets.EditCreationRules(text =>
    {
        File.WriteAllText(policyPath, text + " ");
        return text + "\n";
    }, CancellationToken.None);
    Require(conflict.IsFailure && conflict.ErrorDetails?.Detail == "The file changed since it was reviewed. Open the document again.",
        $"Expected a changed-file refusal: {conflict.ErrorDetails?.Detail}");
    Require(File.ReadAllText(policyPath) == updated + " " && Directory.EnumerateFiles(config).Count() == 1,
        "The conflicting save did not preserve the later edit and clean up its temporary files.");
    Console.WriteLine("Verified the packed Secrets library, byte-preserving move and confirmed/conflicting policy saves.");
}
finally
{
    Directory.Delete(root, recursive: true);
}

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
