using System.Text.Json.Nodes;

namespace SharedKernel.Cryptography.Tests.Unit;

/// <summary>Loads the known-answer vectors that two independent implementations (OpenSSL 3 and Python hashlib) agreed on, and small shared helpers.</summary>
internal static class CryptographyVectors
{
    /// <summary>The environment variable that points to a larger table of the same shape, for the differential run.</summary>
    internal const string OverrideVariable = "CRYPTOGRAPHY_VECTORS";

    /// <summary>The category of tests whose parameters take seconds each.</summary>
    internal const string LargeCategory = "Large";

    private static readonly Lazy<JsonObject> Table = new(() =>
    {
        var path = Environment.GetEnvironmentVariable(OverrideVariable) is { Length: > 0 } custom ? custom : Path.Join(AppContext.BaseDirectory, "CryptographyVectors.json");
        return (JsonObject)JsonNode.Parse(File.ReadAllText(path))!;
    });

    /// <summary>Gets the Argon2id cases that run in milliseconds.</summary>
    internal static IReadOnlyList<JsonObject> SmallArgon2idCases => [.. Cases("argon2id").Where(static item => Number(item, "memory") <= 8192)];

    /// <summary>Gets the Argon2id cases with large memory.</summary>
    internal static IReadOnlyList<JsonObject> LargeArgon2idCases => [.. Cases("argon2id").Where(static item => Number(item, "memory") > 8192)];

    /// <summary>Gets the BLAKE2b cases.</summary>
    internal static IReadOnlyList<JsonObject> Blake2bCases => Cases("blake2b");

    /// <summary>Gets the variable-length hash cases.</summary>
    internal static IReadOnlyList<JsonObject> VariableLengthCases => Cases("hprime");

    /// <summary>Gets the account scheme cases.</summary>
    internal static IReadOnlyList<JsonObject> SchemeCases => Cases("scheme");

    /// <summary>Reads a hexadecimal string member as bytes.</summary>
    internal static byte[] Bytes(JsonObject node, string name) => Convert.FromHexString(node[name]!.GetValue<string>());

    /// <summary>Reads an integer member.</summary>
    internal static int Number(JsonObject node, string name) => node[name]!.GetValue<int>();

    /// <summary>Reads a string member.</summary>
    internal static string Text(JsonObject node, string name) => node[name]!.GetValue<string>();

    /// <summary>Creates a buffer of one repeated byte.</summary>
    internal static byte[] Repeat(byte value, int count) => Enumerable.Repeat(value, count).ToArray();

    /// <summary>Runs one Argon2id case and returns the tag in lower-case hexadecimal.</summary>
    internal static string Derive(JsonObject item)
        => Convert.ToHexStringLower(Argon2idCalls.Derive(Bytes(item, "password"), Bytes(item, "salt"), Number(item, "iterations"), Number(item, "memory"), Number(item, "lanes"),
            Number(item, "length"), Argon2idLimits.Default, Bytes(item, "secret"), Bytes(item, "associatedData")));

    /// <summary>Returns the indexes of the cases whose tag differs from the oracle's.</summary>
    internal static List<int> Mismatches(IReadOnlyList<JsonObject> cases)
    {
        var wrong = new List<int>();
        for (var i = 0; i < cases.Count; i++)
        {
            if (!Derive(cases[i]).Equals(Text(cases[i], "tag"), StringComparison.Ordinal))
            {
                wrong.Add(i);
            }
        }

        return wrong;
    }

    /// <summary>Reports whether Argon2id accepts the parameters, with a zero password and salt of the given length.</summary>
    internal static bool Accepts(int lanes, int iterations, int memory, int saltLength, int tagLength, Argon2idLimits limits)
    {
        try
        {
            Argon2idCalls.Derive("password"u8, new byte[saltLength], iterations, memory, lanes, tagLength, limits);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    /// <summary>Derives a tag with the primitive's default limits.</summary>
    internal static byte[] Tag(byte[] password, byte[] salt, int passes, int memory, int lanes, int length, byte[] secret, byte[] data)
        => Argon2idCalls.Derive(password, salt, passes, memory, lanes, length, Argon2idLimits.Default, secret, data);

    /// <summary>Reads the key derivation settings of a scheme case; Argon2id memory is stored in KiB.</summary>
    internal static BitwardenKdf Settings(JsonObject item)
    {
        var parameters = item["kdf"]!.AsArray();
        return Text(item, "kind") == "pbkdf2"
            ? new BitwardenKdf(false, parameters[0]!.GetValue<int>(), 0, 0)
            : new BitwardenKdf(true, parameters[0]!.GetValue<int>(), parameters[1]!.GetValue<int>() / 1024, parameters[2]!.GetValue<int>());
    }

    private static List<JsonObject> Cases(string name) => [.. Table.Value[name]!.AsArray().Select(static item => (JsonObject)item!)];
}
