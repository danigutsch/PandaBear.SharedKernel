using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One scripted answer of a fake server: a status with a JSON body, a redirect, or no answer at all.</summary>
/// <param name="Status">The status, or zero for a connection that fails.</param>
/// <param name="Body">The JSON or text body.</param>
/// <param name="Location">The redirect target, or <see langword="null"/>.</param>
internal sealed record ScriptedAnswer(HttpStatusCode Status, string Body, string? Location)
{
    /// <summary>Creates an answer with a body.</summary>
    internal static ScriptedAnswer Reply(string body, HttpStatusCode status = HttpStatusCode.OK) => new(status, body, null);

    /// <summary>Creates a redirect.</summary>
    internal static ScriptedAnswer Found(string location) => new(HttpStatusCode.Found, string.Empty, location);

    /// <summary>Creates a failed connection.</summary>
    internal static ScriptedAnswer Reset() => new(0, string.Empty, null);

    /// <summary>Turns the script into a response, or throws as a failed connection does.</summary>
    /// <exception cref="HttpRequestException">The answer is a failed connection.</exception>
    internal HttpResponseMessage Respond()
    {
        if (Status == 0)
        {
            throw new HttpRequestException("connection reset");
        }

        var response = new HttpResponseMessage(Status) { Content = new StringContent(Body, System.Text.Encoding.UTF8, "application/json") };
        if (Location is not null)
        {
            response.Headers.TryAddWithoutValidation("Location", Location);
        }

        return response;
    }
}
