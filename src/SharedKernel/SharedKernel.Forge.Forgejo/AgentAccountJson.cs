using System.Security.Cryptography;
using System.Text.Json;

namespace SharedKernel.Forge.Forgejo;

/// <summary>Writes the requests of <see cref="AgentAccounts"/> and reads the answers of the forge.</summary>
internal static class AgentAccountJson
{
    private const int PasswordLength = 40;
    private const string PasswordCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";

    // An instance can require a character of each kind, so the password always ends with one of each.
    private const string PasswordEnd = "aA1!";

    /// <summary>Returns the request for a restricted account with a random password that is not kept.</summary>
    public static byte[] Create(string name, string email) => Json(writer =>
    {
        writer.WriteString("username", name);
        writer.WriteString("email", email);
        writer.WriteString("full_name", FullName(name));
        writer.WriteString("password", RandomNumberGenerator.GetString(PasswordCharacters, PasswordLength) + PasswordEnd);
        writer.WriteBoolean("must_change_password", false);
        writer.WriteBoolean("restricted", true);
        writer.WriteBoolean("send_notify", false);
    });

    /// <summary>Returns the request that takes away what an agent does not need.</summary>
    public static byte[] Limits() => Json(static writer =>
    {
        writer.WriteBoolean("admin", false);
        writer.WriteBoolean("restricted", true);
        writer.WriteNumber("max_repo_creation", 0);
        writer.WriteBoolean("allow_create_organization", false);
        writer.WriteBoolean("allow_git_hook", false);
        writer.WriteBoolean("allow_import_local", false);
    });

    /// <summary>Returns the request for an access token.</summary>
    public static byte[] Token(string title, IReadOnlyList<string> scopes) => Json(writer =>
    {
        writer.WriteString("name", title);
        writer.WriteStartArray("scopes");
        foreach (var scope in scopes)
        {
            writer.WriteStringValue(scope);
        }

        writer.WriteEndArray();
    });

    /// <summary>Returns the token of an answer, or <see langword="null"/> when it holds none.</summary>
    public static AgentToken? ReadToken(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var value = document.RootElement.GetProperty("sha1").GetString();
            if (!string.IsNullOrEmpty(value) && value.All(char.IsAsciiLetterOrDigit))
            {
                return new AgentToken(document.RootElement.GetProperty("id").GetInt64(), value);
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // WHY: the exception can quote the answer, which holds the token, so it is dropped.
        }

        return null;
    }

    /// <summary>Returns what the account is when it is not the agent that was asked for, or <see langword="null"/>.</summary>
    /// <exception cref="ForgeException">The answer describes no account.</exception>
    public static string? OtherKind(byte[] content, string name, string? email)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var account = document.RootElement;
            if (account.GetProperty("is_admin").GetBoolean())
            {
                return "an administrator";
            }

            if (!account.GetProperty("restricted").GetBoolean() || !string.Equals(account.GetProperty("full_name").GetString(), FullName(name), StringComparison.OrdinalIgnoreCase))
            {
                return "a user, not an agent that this command created";
            }

            return email is null || string.Equals(account.GetProperty("email").GetString(), email, StringComparison.OrdinalIgnoreCase) ? null : "an agent with another email";
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // WHY: the exception can quote the answer, so it is dropped.
            throw new ForgeException($"{AgentAccounts.Operation} returned an invalid response.");
        }
    }

    // Forgejo has no type of account for agents. The full name is the mark, because it can be set in the request that creates
    // the account, so an account whose limits failed is still known, and because people see it.
    private static string FullName(string name) => $"{name} ({AgentAccounts.Type})";

    private static byte[] Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return stream.ToArray();
    }
}
