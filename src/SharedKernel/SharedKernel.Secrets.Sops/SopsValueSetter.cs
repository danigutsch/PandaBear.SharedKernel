using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Unicode;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Sops;

/// <summary>Sets one value in a private copy of an encrypted document with <c>sops set --value-stdin</c>, after requiring a sops release that supports it.</summary>
/// <param name="runner">Runs the sops process.</param>
/// <param name="tool">Builds each sops request.</param>
internal sealed class SopsValueSetter(IToolRunner runner, ProcessSopsTool tool)
{
    /// <summary>The first sops release whose <c>set</c> reads a value from standard input.</summary>
    private static readonly Version MinimumValueStdin = new(3, 11, 0);

    /// <summary>Sets the value at the reference's key path and returns the re-encrypted document.</summary>
    /// <param name="document">The encrypted document.</param>
    /// <param name="format">The document's format.</param>
    /// <param name="identity">The age identity that decrypts the document.</param>
    /// <param name="reference">The key path to set.</param>
    /// <param name="value">The UTF-8 value.</param>
    /// <param name="cancellationToken">Cancels the runs.</param>
    public async Task<Result<string>> Set(ReadOnlyMemory<byte> document, SopsFormat format, AgeIdentityRef identity, SecretRef reference, ReadOnlyMemory<byte> value, CancellationToken cancellationToken)
    {
        var input = JsonString(value.Span);
        if (input is null)
        {
            return Result.Invalid<string>("The value must be valid UTF-8.", "value", "The value must be valid UTF-8.");
        }

        // WHY: set rewrites the file it is given in place, so it gets a private copy. The value is a JSON string on standard input (--value-stdin), never an argument.
        var directory = Directory.CreateTempSubdirectory("sops-");
        try
        {
            var supported = await RequireValueStdin(directory.FullName, cancellationToken).ConfigureAwait(false);
            if (supported.IsFailure)
            {
                return Result.Error<string>(supported.ErrorDetails?.Detail ?? "sops cannot set a value.");
            }

            var copy = await ProcessSopsTool.WritePrivateCopy(directory.FullName, document, format, cancellationToken).ConfigureAwait(false);
            var type = ProcessSopsTool.FormatName(format);
            var call = tool.Request(["set", "--value-stdin", "--input-type", type, "--output-type", type, copy, reference.SopsExtractPath], identity, input, directory.FullName);
            var run = await runner.RunToSuccess("sops", call, cancellationToken).ConfigureAwait(false);
            if (run.IsFailure)
            {
                return Result.Error<string>(run.ErrorDetails?.Detail ?? "sops failed.");
            }

            run.Value.Dispose();
            return Result.Ok(await File.ReadAllTextAsync(copy, cancellationToken).ConfigureAwait(false));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            directory.Delete(recursive: true);
        }
    }

    // The value as a JSON string in a pinned array that the caller zeroes, or null when it is not UTF-8. A worst-case buffer means that no copy is left behind by growing.
    private static byte[]? JsonString(ReadOnlySpan<byte> utf8)
    {
        if (!Utf8.IsValid(utf8))
        {
            return null;
        }

        var buffer = new ArrayBufferWriter<byte>((utf8.Length * 6) + 2);
        try
        {
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStringValue(utf8);
            }

            var pinned = GC.AllocateUninitializedArray<byte>(buffer.WrittenCount, pinned: true);
            buffer.WrittenSpan.CopyTo(pinned);
            return pinned;
        }
        finally
        {
            buffer.Clear();
        }
    }

    private async Task<Result> RequireValueStdin(string directory, CancellationToken cancellationToken)
    {
        var run = await runner.RunToSuccess("sops", tool.Request(["--disable-version-check", "--version"], null, default, directory), cancellationToken).ConfigureAwait(false);
        if (run.IsFailure)
        {
            return Result.Error("sops did not report its version.");
        }

        string text;
        using (var result = run.Value)
        {
            text = result.StandardOutput.RevealUtf8();
        }

        var token = text.Split([' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(static word => word.Length > 0 && char.IsAsciiDigit(word[0]));
        return Version.TryParse(token, out var version) && version >= MinimumValueStdin
            ? Result.Ok()
            : Result.Error("Setting a value needs sops 3.11.0 or newer, the first release whose set reads a value from standard input.");
    }
}
