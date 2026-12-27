using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>The inputs and results of the reference encoder.</summary>
internal static class QrSamples
{
    /// <summary>The content of <c>short.svg</c>.</summary>
    public const string Short = "https://phone.example.invalid/";

    /// <summary>The content of <c>query.svg</c>.</summary>
    public const string Query = "https://phone.example.invalid/releases/obtainium.apk?source=fixture&channel=stable#installer";

    /// <summary>Encodes ASCII text.</summary>
    public static QrCode Encode(string content) => QrCode.Encode(Encoding.ASCII.GetBytes(content));

    /// <summary>Returns text of a length that the reference encoder was given.</summary>
    public static string Letters(int length, int shift) => string.Concat(Enumerable.Range(0, length).Select(index => (char)('a' + (((index * 7) + shift) % 26))));

    /// <summary>Returns the modules, one line for each row.</summary>
    public static string Rows(QrCode code) => string.Concat(Enumerable.Range(0, code.Size).Select(row => Row(code, row) + "\n"));

    private static string Row(QrCode code, int row) => string.Concat(Enumerable.Range(0, code.Size).Select(column => code.IsDark(row, column) ? '1' : '0'));

    /// <summary>Returns the digest of the modules.</summary>
    public static string Digest(QrCode code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(string.Concat(Enumerable.Range(0, code.Size).Select(row => Row(code, row))))));

    /// <summary>Returns a file that the reference encoder wrote.</summary>
    public static string Vector(string name)
    {
        using StreamReader reader = new(typeof(QrSamples).Assembly.GetManifestResourceStream(name).ShouldNotBeNull());
        return reader.ReadToEnd().ReplaceLineEndings("\n");
    }
}
