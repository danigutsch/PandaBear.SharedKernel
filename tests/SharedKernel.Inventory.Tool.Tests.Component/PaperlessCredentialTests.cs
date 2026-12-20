using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Qualifies private bootstrap provenance and both password controls on the document database.</summary>
public sealed class PaperlessCredentialTests
{
    [Theory]
    [InlineData("fresh", true)]
    [InlineData("unavailable-data", false)]
    [InlineData("missing-db", false)]
    [InlineData("missing-web", false)]
    [InlineData("accepts-wrong-password", false)]
    [InlineData("refuses-password", false)]
    [InlineData("signing-mismatch", false)]
    [InlineData("with-oidc", true)]
    [InlineData("no-oidc", true)]
    public async Task Changed_secrets_require_the_existing_database_and_bootstrap_values_before_mutation(string scenario, bool passes)
    {
        // Arrange
        var loaded = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);
        var archive = loaded.ShouldBeSuccess().Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        if (scenario == "no-oidc")
        {
            archive = archive with { Settings = archive.Settings with { OidcProviders = null } };
        }

        string[] ignored = [archive.Library.Readback.TokenSecret, archive.Library.ExportPassphraseSecret];

        // Act
        var opened = await ServicePasswords.Read([archive], (reference, _) =>
        {
            var id = reference.ToString();
            ignored.ShouldNotContain(id);
            return Task.FromResult(Result.Ok(SecretBytes.CopyOf(Encoding.UTF8.GetBytes(id))));
        }, TestContext.Current.CancellationToken);

        // Assert
        using var secrets = opened.ShouldBeSuccess();
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            run.Arguments.ShouldContain(archive.StorageRoot + "/postgres");
            return new(scenario == "unavailable-data" ? 1 : 0, scenario == "missing-db" ? "x" : "");
        });
        var authenticated = 0;
        var variables = new List<string>();
        var guest = new ServiceGuest(observer, (command, input, _) =>
        {
            if (command.ArgumentList.Contains("credential-check"))
            {
                command.ArgumentList[^3].ShouldBe("paperless");
                command.ArgumentList[^2].ShouldBe("archive-db");
                command.ArgumentList[^1].ShouldBe("paperless");
                var isCandidate = Encoding.UTF8.GetString(input) == archive.Settings.DatabasePassword.Secret;
                authenticated++;
                return Task.FromResult((isCandidate ? scenario != "refuses-password" : scenario == "accepts-wrong-password") ? Result.Ok() : Result.Error("access"));
            }

            var variable = command.ArgumentList[^1];
            variables.Add(variable);
            var expected = variable switch
            {
                "PAPERLESS_ADMIN_PASSWORD" => archive.Settings.Owner.Password.Secret,
                "PAPERLESS_SECRET_KEY" => archive.Settings.SigningKey.Secret,
                _ => archive.Settings.OidcProviders?.Secret ?? ""
            };
            Encoding.UTF8.GetString(input).ShouldBe(expected);
            return Task.FromResult(scenario == "signing-mismatch" && variable == "PAPERLESS_SECRET_KEY" ? Result.Error("mismatch") : Result.Ok());
        });
        Dictionary<string, string> members = new(StringComparer.Ordinal);
        if (scenario is not ("fresh" or "unavailable-data" or "missing-db"))
        {
            members.Add("archive-db", "database-container");
            if (scenario != "missing-web")
            {
                members.Add("archive", "web-container");
            }
        }

        var verified = await PaperlessCredentials.Check(archive, guest, secrets, members, TestContext.Current.CancellationToken);
        verified.IsSuccess.ShouldBe(passes);
        if (scenario is "with-oidc" or "no-oidc")
        {
            authenticated.ShouldBe(2);
            variables.ShouldBe(["PAPERLESS_ADMIN_PASSWORD", "PAPERLESS_SECRET_KEY", "PAPERLESS_SOCIALACCOUNT_PROVIDERS"]);
        }
    }
}
