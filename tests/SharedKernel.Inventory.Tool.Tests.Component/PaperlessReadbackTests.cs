using System.Net;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Secrets;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the original download, independent custody and the bound on untrusted response content.</summary>
public sealed class PaperlessReadbackTests
{
    [Theory]
    [InlineData("correct", true)]
    [InlineData("public", false)]
    [InlineData("bad-token", false)]
    [InlineData("missing", false)]
    [InlineData("redirect", false)]
    [InlineData("length", false)]
    [InlineData("long-stream", false)]
    [InlineData("short-stream", false)]
    [InlineData("changed", false)]
    [InlineData("transport", false)]
    public async Task Verifies_the_private_original_and_bounds_each_response(string fault, bool accepted)
    {
        // Arrange
        var result = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);
        var archive = result.ShouldBeSuccess().Services.OfType<PaperlessService>().ShouldHaveSingleItem();
        var visits = 0;
        using var handler = new DelegateHttpMessageHandler(message =>
        {
            visits++;
            if (message.RequestUri!.AbsolutePath == "/api/ui_settings/")
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"user":{"username":"archive-reader","is_staff":false,"is_superuser":false},"permissions":["view_document"]}""", Encoding.UTF8, "application/json") };
            }

            message.RequestUri.AbsoluteUri.ShouldBe("https://archive.example.test/api/documents/1/download/?original=true");
            if (message.Headers.Authorization is null)
            {
                return new HttpResponseMessage(fault == "public" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
            }

            message.Headers.Authorization.Scheme.ShouldBe("Token");
            if (fault == "transport")
            {
                throw new HttpRequestException("synthetic");
            }

            const string original = "Cedar document archive receipt for the synthetic orchard inventory.\n";
            var status = fault switch { "missing" => HttpStatusCode.NotFound, "redirect" => HttpStatusCode.Redirect, _ => HttpStatusCode.OK };
            var data = fault switch { "short-stream" or "length" => original[1..], "long-stream" => original + "x", "changed" => original.ToUpperInvariant(), _ => original };
            var response = new HttpResponseMessage(status) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(data)) };
            if (fault is "short-stream" or "long-stream")
            {
                response.Content.Headers.ContentLength = null;
            }

            return response;
        });
        using var client = new HttpClient(handler);
        using var secret = SecretBytes.CopyOf(Encoding.UTF8.GetBytes(fault == "bad-token" ? "broken" : new string('b', 40)));

        // Act
        var checkedDocument = await PaperlessReadback.Check(client, archive, secret, TestContext.Current.CancellationToken);

        // Assert
        checkedDocument.IsSuccess.ShouldBe(accepted);
        visits.ShouldBe(fault is "public" or "bad-token" ? 1 : 3);
    }
}
