using System.Net;
using System.Text;

namespace SharedKernel.Branding.Tests.Unit;

/// <summary>Builds the management client and the responses its tests feed it.</summary>
internal static class BrandingManagementClientFixtures
{
    private const string Body = """
        {"brandName":"B","primaryColor":"#112233","accentColor":"#445566","backgroundColor":"#FFFFFF","textColor":"#000000",
         "headingFontFamily":"Georgia","bodyFontFamily":"system-ui","logoUri":null,"sourceEpoch":"11111111-1111-7111-8111-111111111111","sourceRevision":3}
        """;

    /// <summary>Ok for the tests.</summary>
    internal static HttpResponseMessage Ok(string? entityTag)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Body, Encoding.UTF8, "application/json")
        };
        if (entityTag is not null)
        {
            response.Headers.TryAddWithoutValidation("ETag", entityTag);
        }

        return response;
    }

    /// <summary>Create for the tests.</summary>
    internal static (BrandingManagementClient Client, TestHttpMessageHandler Handler) Create(HttpResponseMessage response)
    {
        var handler = new TestHttpMessageHandler(response);
        var client = new BrandingManagementClient(new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://branding.example.test") });
        return (client, handler);
    }
}
