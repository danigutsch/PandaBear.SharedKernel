using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>One decoded multipart upload: its text fields and the bytes of its file part.</summary>
/// <param name="Fields">The text fields by name.</param>
/// <param name="File">The bytes of the <c>assetData</c> part.</param>
/// <param name="FileName">The file name of the <c>assetData</c> part.</param>
internal sealed record FakeImmichUpload(Dictionary<string, string> Fields, byte[] File, string FileName)
{
    /// <summary>Decodes a multipart body; the bytes map one to one to characters so that binary parts survive.</summary>
    internal static FakeImmichUpload Parse(byte[] body, string boundary)
    {
        var text = Encoding.Latin1.GetString(body);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        var file = Array.Empty<byte>();
        var fileName = string.Empty;
        foreach (var part in text.Split("--" + boundary, StringSplitOptions.RemoveEmptyEntries))
        {
            var split = part.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (split < 0)
            {
                continue;
            }

            var headers = part[..split];
            var content = part[(split + 4)..];
            content = content.EndsWith("\r\n", StringComparison.Ordinal) ? content[..^2] : content;
            var name = Between(headers, "name");
            if (headers.Contains("filename=", StringComparison.Ordinal))
            {
                file = Encoding.Latin1.GetBytes(content);
                fileName = Between(headers, "filename");
            }
            else if (name.Length > 0)
            {
                fields[name] = content;
            }
        }

        return new(fields, file, fileName);
    }

    private static string Between(string headers, string parameter)
    {
        var match = Regex.Match(headers, "(?<![a-z])" + parameter + "=\"?([^\";\r\n]*)\"?", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
        return match.Success ? match.Groups[1].Value : string.Empty;
    }
}
