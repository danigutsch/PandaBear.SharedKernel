using System.CommandLine;
using System.Net;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Supplies independent native responses to the site monitoring command.</summary>
internal static class MonitoringCommandFixture
{
    private static string Site => Path.Join(AppContext.BaseDirectory, "Sites", "monitoring.yaml");

    /// <summary>Returns a synthetic redirect from the primary notification server.</summary>
    internal static HttpResponseMessage Redirect(string scenario)
    {
        var response = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
        response.Headers.Location = scenario switch
        {
            "missing" => null,
            "foreign" => new Uri("https://other.example/health"),
            _ => new Uri("/health/readiness", UriKind.Relative)
        };
        return response;
    }

    /// <summary>Builds a native response for a healthy path or the requested single mutation.</summary>
    internal static HttpResponseMessage Reply(int index, bool reject, string? change)
    {
        var response = new HttpResponseMessage(index switch
        {
            0 => HttpStatusCode.Found,
            3 or 6 => HttpStatusCode.Unauthorized,
            4 or 8 => HttpStatusCode.Forbidden,
            _ => HttpStatusCode.OK
        });
        response.Headers.Location = new Uri("https://accounts.workshop.example/application/o/authorize/?state=opaque");
        response.Content = new StringContent(index == 5 ? """{"status":"UP"}""" : """{"healthy":true}""", Encoding.UTF8, "application/json");
        foreach (var header in new[] { "strict-transport-security", "X-content-type-options", "Referrer-Policy", "X-Frame-Options" })
        {
            response.Headers.TryAddWithoutValidation(header, "configured");
        }

        if (reject)
        {
            response.StatusCode = HttpStatusCode.BadGateway;
        }

        if (change is not null)
        {
            Change(response, change);
        }

        return response;
    }

    private static void Change(HttpResponseMessage response, string change)
    {
        if (change is "relative" or "origin" or "path")
        {
            response.Headers.Location = change switch
            {
                "relative" => new Uri("/login/", UriKind.Relative),
                "origin" => new Uri("https://other.example/application/o/authorize/"),
                _ => new Uri("https://accounts.workshop.example/elsewhere/")
            };
        }
        else if (change == "missing")
        {
            response.Headers.Remove("X-Frame-Options");
        }
        else if (change == "forbidden")
        {
            response.Headers.TryAddWithoutValidation("Server", "gateway");
        }
        else
        {
            response.Content.Dispose();
            var body = change switch
            {
                "type" => """{"healthy":"true"}""",
                "oversize" => new string('a', 65537),
                "down" => """{"status":"DOWN"}""",
                "array" => "[]",
                _ => "invalid private-body"
            };
            response.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
    }

    /// <summary>Invokes the original operator command with its normal site parser and a controlled HTTP transport.</summary>
    internal static async Task<(int Exit, string Output, string Error)> Invoke(TestHttpMessageHandler native, string pair = "workshop", string timeout = "10")
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var root = new RootCommand { MonitoringCommandLine.Create(() => native) };
        var parsed = root.Parse(["monitoring", "verify", "--site", Site, "--pair", pair, "--timeout", timeout]);
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null },
            TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }
}
