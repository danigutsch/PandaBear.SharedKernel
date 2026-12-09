using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Formats the parts of a finding that come from a service, so that a finding stays one short, printable line.</summary>
internal static class SmokeText
{
    /// <summary>Formats an HTTP status, or says that the service did not answer.</summary>
    internal static string Status(int status)
        => status == 0 ? "no answer within the deadline, or the connection failed" : string.Create(CultureInfo.InvariantCulture, $"HTTP {status}");

    /// <summary>Returns at most 200 printable characters of a body, with every secret removed.</summary>
    /// <param name="body">The body to excerpt.</param>
    /// <param name="secrets">Values that must never appear in a finding.</param>
    internal static string Excerpt(string body, params ReadOnlySpan<string> secrets)
    {
        var text = body.Length > 200 ? body[..200] : body;
        foreach (var secret in secrets)
        {
            if (secret.Length > 0)
            {
                text = text.Replace(secret, "***", StringComparison.Ordinal);
            }
        }

        return string.Concat(text.Select(static c => char.IsControl(c) ? ' ' : c));
    }
}
