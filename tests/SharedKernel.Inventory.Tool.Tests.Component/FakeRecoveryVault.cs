using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Vaultwarden with the API-key sign-in, the profile, one item and one attachment that a recovery check reads.</summary>
internal sealed class FakeRecoveryVault
{
    /// <summary>The id of the test account.</summary>
    internal const string UserId = "11111111-1111-4111-8111-111111111111";

    /// <summary>The id of the item.</summary>
    internal const string CipherId = "22222222-2222-4222-8222-222222222222";

    /// <summary>The id of the attachment.</summary>
    internal const string AttachmentId = "33333333-3333-4333-8333-333333333333";

    /// <summary>The account's API key secret.</summary>
    internal const string ApiKey = "api-key-value";

    /// <summary>The bytes that the attachment serves.</summary>
    internal const string AttachmentBytes = "attachment-bytes";

    /// <summary>A well-formed type 2 encrypted string of zero bytes.</summary>
    internal static readonly string Encrypted = "2." + Convert.ToBase64String(new byte[16]) + "|" + Convert.ToBase64String(new byte[32]) + "|" + Convert.ToBase64String(new byte[32]);

    /// <summary>Gets the requests that reached the server.</summary>
    internal List<(string Method, string Path)> Requests { get; } = [];

    /// <summary>Gets every request in full.</summary>
    internal List<CapturedRequest> Captured { get; } = [];

    /// <summary>Gets or sets a value indicating whether the server does not answer.</summary>
    internal bool Down { get; set; }

    /// <summary>Gets or sets a value indicating whether the item was deleted.</summary>
    internal bool ItemMissing { get; set; }

    /// <summary>Gets or sets the item's notes.</summary>
    internal string? Notes { get; set; } = Encrypted;

    /// <summary>Gets or sets the item's key.</summary>
    internal string? Key { get; set; }

    /// <summary>Gets or sets the item's deletion date.</summary>
    internal string? DeletedDate { get; set; }

    /// <summary>Gets or sets the item's organization.</summary>
    internal string? OrganizationId { get; set; }

    /// <summary>Gets or sets the email that the profile reports.</summary>
    internal string Email { get; set; } = "tester@example.test";

    /// <summary>Gets or sets the bytes that the attachment serves.</summary>
    internal string Attachment { get; set; } = AttachmentBytes;

    /// <summary>Gets or sets the attachment's id on the item.</summary>
    internal string ListedAttachment { get; set; } = AttachmentId;

    /// <summary>Gets or sets a value indicating whether the profile answers an error.</summary>
    internal bool ProfileFails { get; set; }

    /// <summary>Gets or sets a value indicating whether the attachment is not served.</summary>
    internal bool AttachmentMissing { get; set; }

    /// <summary>Gets or sets a value indicating whether the token endpoint answers a malformed document.</summary>
    internal bool TokenMalformed { get; set; }

    /// <summary>Gets or sets a value indicating whether the profile's email is a number, which no vault serves.</summary>
    internal bool ProfileEmailIsNumber { get; set; }

    /// <summary>Gets or sets the origin of the attachment's download address.</summary>
    internal string AttachmentOrigin { get; set; } = "https://vault.test";

    /// <summary>Gets or sets the path of the attachment's download address, or <see langword="null"/> for its own.</summary>
    internal string? AttachmentPath { get; set; }

    /// <summary>Gets or sets a value indicating whether the attachment is larger than the read limit.</summary>
    internal bool AttachmentIsHuge { get; set; }

    /// <summary>Gets or sets the number of requests after which the server stops answering, or 0 for never.</summary>
    internal int DownAfter { get; set; }

    /// <summary>Gets or sets the body of the sign-in answer, or <see langword="null"/> for the issued token.</summary>
    internal string? TokenBody { get; set; }

    /// <summary>Gets or sets the item's id as the server serves it.</summary>
    internal string ServedId { get; set; } = CipherId;

    /// <summary>Gets or sets the item's name.</summary>
    internal string? Name { get; set; } = Encrypted;

    /// <summary>Gets or sets a value indicating whether the attachment is listed without an address.</summary>
    internal bool AttachmentWithoutUrl { get; set; }

    /// <summary>Gets or sets a value indicating whether the item lists no attachments at all.</summary>
    internal bool NoAttachments { get; set; }

    /// <summary>Gets the number of failed sign-ins.</summary>
    internal int Failures { get; private set; }

    /// <summary>Answers one request.</summary>
    internal async Task<HttpResponseMessage> Handle(HttpRequestMessage request)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
        return Respond(request, body);
    }

    private HttpResponseMessage Respond(HttpRequestMessage request, string body)
    {
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add((request.Method.Method, path));
        Captured.Add(CapturedRequest.From(request, body));
        if (Down || (DownAfter > 0 && Requests.Count > DownAfter))
        {
            throw new HttpRequestException("connection refused");
        }

        if (path == "/identity/connect/token")
        {
            return Token(body);
        }

        return request.Headers.Authorization?.Parameter == "access-value" ? Resource(path) : Json(HttpStatusCode.Unauthorized, "{}");
    }

    private HttpResponseMessage Resource(string path)
    {
        return path switch
        {
            "/api/accounts/profile" => ProfileFails ? Json(HttpStatusCode.InternalServerError, "{}") : Json(HttpStatusCode.OK, ProfileEmailIsNumber ? """{"email":7}""" : new JsonObject { ["email"] = Email }.ToJsonString()),
            $"/api/ciphers/{CipherId}" => ItemMissing ? Json(HttpStatusCode.NotFound, "{}") : Json(HttpStatusCode.OK, Cipher()),
            $"/attachments/{CipherId}/{AttachmentId}" => AttachmentMissing ? Json(HttpStatusCode.NotFound, "{}") : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(AttachmentIsHuge ? new byte[1_100_000] : Encoding.UTF8.GetBytes(Attachment)) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    private HttpResponseMessage Token(string body)
    {
        if (!body.Contains("client_secret=" + ApiKey, StringComparison.Ordinal) || !body.Contains("client_id=user." + UserId, StringComparison.Ordinal))
        {
            Failures++;
            return Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant","error_description":"Invalid API key"}""");
        }

        return Json(HttpStatusCode.OK, TokenMalformed ? "<html>" : TokenBody ?? """{"access_token":"access-value"}""");
    }

    private string Cipher()
        => new JsonObject
        {
            ["id"] = ServedId,
            ["name"] = Name,
            ["notes"] = Notes,
            ["key"] = Key,
            ["organizationId"] = OrganizationId,
            ["deletedDate"] = DeletedDate,
            ["attachments"] = NoAttachments ? null : new JsonArray(new JsonObject { ["id"] = ListedAttachment, ["url"] = AttachmentWithoutUrl ? null : $"{AttachmentOrigin}{AttachmentPath ?? $"/attachments/{CipherId}/{AttachmentId}"}?token=signed-value" })
        }.ToJsonString();

    private static HttpResponseMessage Json(HttpStatusCode status, string body) => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
