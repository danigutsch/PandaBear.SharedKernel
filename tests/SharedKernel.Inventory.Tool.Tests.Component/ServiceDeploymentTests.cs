using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using System.Text;
using SharedKernel.Secrets;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the shared service dispatcher at its observation, credential and native execution boundaries.</summary>
public sealed class ServiceDeploymentTests
{
    [Theory]
    [InlineData("plan", "new", true, 0, 0)]
    [InlineData("verify", "new", false, 0, 0)]
    [InlineData("verify", "matched", true, 0, 0)]
    [InlineData("plan", "pending", true, 0, 0)]
    [InlineData("verify", "pending", false, 0, 0)]
    [InlineData("apply", "matched", true, 0, 0)]
    [InlineData("apply", "fenced", false, 0, 0)]
    [InlineData("plan", "fenced", true, 0, 0)]
    [InlineData("verify", "fenced", false, 0, 0)]
    [InlineData("apply", "capture-journal", false, 0, 0)]
    [InlineData("apply", "restore-journal", false, 0, 0)]
    [InlineData("apply", "moved", false, 0, 0)]
    [InlineData("apply", "new", true, 0, 1)]
    [InlineData("apply", "refused-secret", false, 0, 0)]
    [InlineData("apply", "bad-password", false, 2, 0)]
    [InlineData("apply", "trust-auth", false, 1, 0)]
    [InlineData("apply", "initialized", false, 0, 0)]
    [InlineData("apply", "cipher", true, 2, 1)]
    [InlineData("apply", "native-failure", false, 0, 1)]
    [InlineData("apply", "readback-failure", false, 0, 1)]
    public async Task Dispatch_fences_changes_and_requires_independent_readback(string verb, string scenario, bool success, int probes, int applies)
    {
        // Arrange
        var site = ServiceArtifactFixture.Site();
        var images = new Dictionary<string, string>(StringComparer.Ordinal) { ["forge"] = "forge-image", ["store"] = "store-image" };
        using var inputs = new ServiceInputs(Directory.CreateTempSubdirectory(), "reviewed-yaml"u8.ToArray(), "digest", images, "credentials");
        var state = scenario switch
        {
            "refused-secret" or "native-failure" or "readback-failure" => "new",
            "bad-password" or "trust-auth" => "cipher",
            _ => scenario
        };
        var pending = "-";
        var observer = ServiceObservationFixture.Runner(() => state, () => pending);
        var writes = 0;
        var accepted = 0;
        var authentications = 0;
        var retained = Array.Empty<byte>();
        var guest = new ServiceGuest(observer, (command, bytes, _) =>
        {
            if (command.FileName == "/usr/bin/docker")
            {
                authentications++;
                return Task.FromResult(scenario == "trust-auth" || scenario == "cipher" && authentications == 2 ? Result.Ok() : Result.Error("refused"));
            }

            if (command.ArgumentList.Contains(GuestServiceFiles.Accept))
            {
                accepted++;
                bytes.ShouldBeEmpty();
                command.ArgumentList.ShouldContain(pending);
                pending = "-";
                return Task.FromResult(Result.Ok());
            }

            var script = command.ArgumentList.IndexOf(GuestServiceFiles.Apply);
            pending = command.ArgumentList[script + 10];
            writes++;
            retained = bytes;
            Encoding.UTF8.GetString(bytes).ShouldBe("reviewed-yamlDB_PASS=\"fixture$$credential\"\n");
            command.ArgumentList.Any(static argument => argument.Contains("fixture$credential", StringComparison.Ordinal)).ShouldBeFalse();
            state = scenario == "readback-failure" ? "image" : "matched";
            return Task.FromResult(scenario == "native-failure" ? Result.Error("failed") : Result.Ok());
        });
        using var report = new InvariantStringWriter();

        // Act
        var result = await new ServiceDeployment(site.Hosts[0], [.. site.Services], guest, inputs).Run(verb,
            async (databases, ct) => await ServicePasswords.Read(databases, (_, _) => Task.FromResult(scenario == "refused-secret"
                ? Result.Error<SecretBytes>("fixture$credential") : Result.Ok(SecretBytes.CopyOf("fixture$credential"u8))), ct), report, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBe(success);
        if (scenario == "pending")
        {
            report.ToString().ShouldContain("finish independent service readback", StringComparison.Ordinal);
        }

        if (scenario == "fenced")
        {
            report.ToString().Trim().ShouldBe("resolve recovery or database availability before reconciling store");
        }
        authentications.ShouldBe(probes);
        writes.ShouldBe(applies);
        accepted.ShouldBe(success ? applies : 0);
        if (applies != 0)
        {
            var cleared = pending == "-";
            cleared.ShouldBe(success);
        }
        retained.All(static value => value == 0).ShouldBeTrue();
        report.ToString().ShouldNotContain("fixture$credential", StringComparison.Ordinal);
        result.ErrorDetails?.Detail.ShouldNotContain("fixture$credential", StringComparison.Ordinal);
    }
}
