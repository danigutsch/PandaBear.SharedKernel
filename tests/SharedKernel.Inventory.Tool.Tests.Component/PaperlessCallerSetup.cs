using System.Net;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the settings answer and runs the document readback against a scripted archive.</summary>
internal static class PaperlessCallerSetup
{
    /// <summary>The synthetic original that the scripted archive serves.</summary>
    public const string Original = "Cedar document archive receipt for the synthetic orchard inventory.\n";

    /// <summary>Builds the <c>ui_settings</c> answer of a token whose account has the given flags and permission.</summary>
    public static string Settings(string user, bool superuser = false, bool staff = false, string permission = "view_document")
        => $$"""{"user":{"id":3,"username":"{{user}}","is_staff":{{(staff ? "true" : "false")}},"is_superuser":{{(superuser ? "true" : "false")}},"groups":[]},"settings":{},"permissions":["{{permission}}","view_tag","view_uisettings"]}""";

    /// <summary>Runs the readback for the declared reader and returns its outcome and the requests it made.</summary>
    public static async Task<(Result Outcome, List<string> Paths)> Check(string? settings, string? declaredUser = "archive-reader", bool settingsForbidden = false)
    {
        var read = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);
        var site = read.ShouldBeSuccess();
        var archive = site.Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        archive = archive with { Library = archive.Library with { Readback = archive.Library.Readback with { Username = declaredUser } } };
        var paths = new List<string>();
        using var handler = new DelegateHttpMessageHandler(message =>
        {
            paths.Add(message.RequestUri!.AbsolutePath + (message.Headers.Authorization is null ? " anonymous" : " token"));
            if (message.Headers.Authorization is null)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            return message.RequestUri.AbsolutePath == "/api/ui_settings/"
                ? settingsForbidden
                    ? new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{\"detail\":\"You do not have permission to perform this action.\"}", Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(settings ?? "{}", Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(Original)) };
        });
        using var client = new HttpClient(handler);
        using var secret = SecretBytes.CopyOf(Encoding.UTF8.GetBytes(new string('b', 40)));
        return (await PaperlessReadback.Check(client, archive, secret, TestContext.Current.CancellationToken), paths);
    }
}
