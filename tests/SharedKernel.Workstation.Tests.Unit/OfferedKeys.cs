using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Makes declared keys and the documents that are compared with them, in which <c>KEY1</c> to <c>KEY3</c> and <c>RSA</c> stand for entries.</summary>
internal static class OfferedKeys
{
    /// <summary>Returns declared keys with the numbers, each with a comment.</summary>
    public static InboundKeys Declared(params byte[] numbers) =>
        new() { Device = "desk", AuthorizedKeys = [.. numbers.Select(static number => $"{Entry(number)} declared {number}")] };

    /// <summary>Returns a document whose member <c>example.keys</c> has the value.</summary>
    public static byte[] Member(string value) => Encoding.UTF8.GetBytes(Filled($$"""{ "other": 1, "example.keys": {{value}} }"""));

    /// <summary>Puts the entries into a text.</summary>
    public static string Filled(string json) => json
        .Replace("KEY1", Entry(1), StringComparison.Ordinal)
        .Replace("KEY2", Entry(2), StringComparison.Ordinal)
        .Replace("KEY3", Entry(3), StringComparison.Ordinal)
        .Replace("RSA", "ssh-rsa " + SshKeys.OfFields("ssh-rsa", [3, 257]), StringComparison.Ordinal);

    private static string Entry(byte number) => "ssh-ed25519 " + SshKeys.Ed25519(number);
}
