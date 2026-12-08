using SharedKernel.InfrastructureInventory.Yaml.Tests;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises reviewed bytes, encrypted snapshot custody and recipient verification without contacting a host.</summary>
public sealed class ServiceInputsTests
{
    [Theory]
    [InlineData("matched")]
    [InlineData("wrong-digest")]
    [InlineData("unsafe-path")]
    [InlineData("wrong-service")]
    [InlineData("bad-ciphertext")]
    [InlineData("missing-file")]
    public async Task Reading_inputs_revalidates_the_approved_bytes_and_exact_secret_recipients(string fault)
    {
        using var root = new TemporaryDirectory();
        var token = TestContext.Current.CancellationToken;
        var samples = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab");
        var owners = (await InventoryYamlReader.ReadFile(Path.Combine(samples, "site.yaml"), token)).Value;
        var site = ServiceArtifactFixture.Site() with
        {
            RecipientGroups = owners.RecipientGroups,
            Secrets = [new InventorySecret("passwords.sops.yaml", owners.Secrets.ShouldHaveSingleItem().RecipientGroup)]
        };
        var original = Path.Combine(samples, "shared.sops.yaml");
        var cipher = Path.Combine(root.Path, "passwords.sops.yaml");
        if (fault == "bad-ciphertext")
        {
            await File.WriteAllTextAsync(cipher, "private-fixture-marker", token);
        }
        else if (fault != "missing-file")
        {
            File.Copy(original, cipher);
        }

        var bytes = Encoding.UTF8.GetBytes(fault == "wrong-service" ? "{}" : ServiceArtifactFixture.Compose);
        await File.WriteAllBytesAsync(Path.Combine(root.Path, "compose.yaml"), bytes, token);
        var digest = fault == "wrong-digest" ? new string('0', 64) : Convert.ToHexString(SHA256.HashData(bytes));
        var result = await ServiceInputs.Read(site, "host", root.Path, fault == "unsafe-path" ? "../compose.yaml" : "compose.yaml", digest, token);

        if (fault == "matched")
        {
            using var inputs = result.ShouldBeSuccess();
            inputs.Compose.ShouldBe(bytes);
            inputs.Credentials.Length.ShouldBe(64);
            var copy = await File.ReadAllBytesAsync(Path.Combine(inputs.SecretRoot, "passwords.sops.yaml"), token);
            copy.ShouldBe(await File.ReadAllBytesAsync(original, token));
        }
        else
        {
            result.IsFailure.ShouldBeTrue();
            result.ErrorDetails!.Detail.ShouldNotContain("private-fixture-marker", StringComparison.Ordinal);
        }
    }
}
