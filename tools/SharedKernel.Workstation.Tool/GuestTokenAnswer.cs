using System.Net;
using System.Security.Authentication;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>
/// Reads what GitHub says about a new token before anything uses it: a token that can do more than requested is refused. It also tells the failures
/// that a later run meets again from those that it may not meet.
/// </summary>
/// <param name="inner">Sends the request.</param>
/// <param name="repositories">The names of the requested repositories.</param>
/// <param name="permissions">The requested permissions.</param>
internal sealed class GuestTokenAnswer(HttpMessageHandler inner, IReadOnlyList<string> repositories, IReadOnlyDictionary<string, string> permissions)
    : DelegatingHandler(inner)
{
    private const int MaxAnswer = 1024 * 1024;

    /// <summary>Gets why the token must not be used, or <see langword="null"/>. It holds nothing that GitHub answered.</summary>
    public string? Problem { get; private set; }

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception) when (exception.InnerException is AuthenticationException cause)
        {
            Problem = $"The TLS connection to GitHub failed: {cause.Message}";
            throw;
        }

        var content = await BoundedReader.ReadContent(response.Content, MaxAnswer, cancellationToken).ConfigureAwait(false);
        if (content is null)
        {
            Problem = "GitHub answered with more than 1 MiB. No token was sent.";
        }
        else if (response.StatusCode == HttpStatusCode.Created && !IsLimited(content))
        {
            Problem = "GitHub returned a token that is not limited to the declared repositories and permissions. It was not sent.";
        }

        ByteArrayContent copy = new(content ?? []);
        copy.Headers.ContentType = response.Content.Headers.ContentType;
        response.Content.Dispose();
        response.Content = copy;
        return response;
    }

    private static int Rank(string? level) => level switch
    {
        "read" => 1,
        "write" => 2,
        _ => int.MaxValue,
    };

    private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private bool IsLimited(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var answer = document.RootElement;
            return Text(answer.GetProperty("repository_selection")) == "selected"
                && answer.GetProperty("permissions").EnumerateObject().All(IsRequested)
                && answer.GetProperty("repositories") is var listed && listed.GetArrayLength() > 0 && listed.EnumerateArray().All(IsRequested);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return false;
        }
    }

    private bool IsRequested(JsonElement repository) => repositories.Contains(Text(repository.GetProperty("name")), StringComparer.OrdinalIgnoreCase);

    // WHY: GitHub gives every token the read access to the metadata of its repositories.
    private bool IsRequested(JsonProperty permission) =>
        permissions.TryGetValue(permission.Name, out var requested) && Rank(Text(permission.Value)) <= Rank(requested)
        || (permission.Name == "metadata" && Text(permission.Value) == "read");
}
