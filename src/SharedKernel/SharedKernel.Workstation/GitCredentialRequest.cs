using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Workstation;

/// <summary>
/// The description of a credential that Git writes to a credential helper, as
/// <see href="https://git-scm.com/docs/git-credential#IOFMT">lines of <c>key=value</c></see>. The password stays bytes, so no text of
/// it is left in memory after <see cref="Dispose"/>.
/// </summary>
public sealed class GitCredentialRequest : IDisposable
{
    /// <summary>The most bytes that a description may have.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>The most bytes of a password. <c>secret-tool store</c> reads 8192 bytes and keeps a longer password cut, with exit code 0.</summary>
    public const int MaxPasswordBytes = 4096;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private byte[]? _password;

    private GitCredentialRequest()
    {
    }

    /// <summary>Gets the protocol, or <see langword="null"/>.</summary>
    public string? Protocol { get; private set; }

    /// <summary>Gets the host, with its port when Git names one, or <see langword="null"/>.</summary>
    public string? Host { get; private set; }

    /// <summary>Gets the user name, or <see langword="null"/>.</summary>
    public string? UserName { get; private set; }

    /// <summary>Gets the password, or <see langword="null"/>.</summary>
    // WHY: null would convert to empty memory here, and a request without a password must not look like one with an empty password.
    public ReadOnlyMemory<byte>? Password => _password is { } password ? new ReadOnlyMemory<byte>(password) : default(ReadOnlyMemory<byte>?);

    /// <summary>Reads the lines up to the first empty one. Other keys than the four are ignored, and an empty value counts as none.</summary>
    /// <param name="input">What Git wrote.</param>
    /// <exception cref="InvalidOperationException">
    /// The input is too large, a line has no <c>=</c>, or one of the four values has a control character, is not UTF-8, starts with
    /// <c>-</c>, or is a password that is too long. No message has a part of a value.
    /// </exception>
    public static GitCredentialRequest Parse(ReadOnlySpan<byte> input)
    {
        if (input.Length > MaxBytes)
        {
            throw new InvalidOperationException("The description of the credential is larger than 64 KiB.");
        }

        GitCredentialRequest request = new();
        try
        {
            foreach (var range in input.Split((byte)'\n'))
            {
                var line = input[range];
                if (line.IsEmpty)
                {
                    break;
                }

                var separator = line.IndexOf((byte)'=');
                if (separator < 0)
                {
                    throw new InvalidOperationException("A line of the description of the credential has no =.");
                }

                request.Set(line[..separator], line[(separator + 1)..]);
            }

            return request;
        }
        catch
        {
            request.Dispose();
            throw;
        }
    }

    /// <summary>Reports whether bytes of UTF-8 have a control character of ASCII or of the range U+0080 to U+009F.</summary>
    public static bool HasControlCharacter(ReadOnlySpan<byte> value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] is < 0x20 or 0x7f || (value[index] == 0xc2 && index + 1 < value.Length && value[index + 1] is >= 0x80 and <= 0x9f))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_password);
        _password = null;
    }

    private void Set(ReadOnlySpan<byte> key, ReadOnlySpan<byte> value)
    {
        if (key.SequenceEqual("protocol"u8))
        {
            Protocol = Text("protocol", value);
        }
        else if (key.SequenceEqual("host"u8))
        {
            Host = Text("host", value);
        }
        else if (key.SequenceEqual("username"u8))
        {
            UserName = Text("username", value);
        }
        else if (key.SequenceEqual("password"u8))
        {
            Check("password", value);
            if (value.Length > MaxPasswordBytes)
            {
                throw new InvalidOperationException("The password of the credential is longer than 4096 bytes.");
            }

            // WHY: Git lets a later line replace an earlier one.
            Dispose();
            _password = value.IsEmpty ? null : value.ToArray();
        }
    }

    private static string? Text(string key, ReadOnlySpan<byte> value)
    {
        Check(key, value);

        // WHY: The value becomes an argument of secret-tool, which reads every argument that starts with a hyphen as an option.
        if (value is [(byte)'-', ..])
        {
            throw new InvalidOperationException($"The {key} of the credential starts with -.");
        }

        try
        {
            return value.IsEmpty ? null : StrictUtf8.GetString(value);
        }
        catch (DecoderFallbackException)
        {
            throw new InvalidOperationException($"The {key} of the credential is not UTF-8.");
        }
    }

    private static void Check(string key, ReadOnlySpan<byte> value)
    {
        if (HasControlCharacter(value))
        {
            throw new InvalidOperationException($"The {key} of the credential has a control character.");
        }
    }
}
