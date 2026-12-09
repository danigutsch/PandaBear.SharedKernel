using System.Security.Cryptography;
using System.Text;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Age;

/// <summary>Derives the single distinct public recipient of native age identity text using <c>age-keygen -y</c>.</summary>
public sealed class NativeIdentityReader
{
    private readonly IToolRunner _runner;
    private readonly string _keygen;

    /// <summary>Creates a reader for a locally installed age-keygen.</summary>
    /// <param name="runner">Runs the program with key material on standard input.</param>
    /// <param name="ageKeygenPath">The absolute path of age-keygen.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The executable path is relative.</exception>
    public NativeIdentityReader(IToolRunner runner, string ageKeygenPath)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(ageKeygenPath);
        if (!Path.IsPathFullyQualified(ageKeygenPath))
        {
            throw new ArgumentException("The age-keygen path must be absolute.", nameof(ageKeygenPath));
        }

        _runner = runner;
        _keygen = ageKeygenPath;
    }

    /// <summary>Inspects native key lines, allowing comments, blank lines and repeated copies of one identity.</summary>
    /// <param name="identity">The caller's bounded private input. The caller retains ownership of its memory.</param>
    /// <param name="cancellationToken">Cancels the inspection and the child process.</param>
    /// <returns>The public recipient, or a redacted error for unsupported input, failed inspection or multiple distinct recipients.</returns>
    public async Task<Result<AgeRecipient>> Read(ReadOnlyMemory<byte> identity, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = identity.ToArray();
        try
        {
            if (!HasNativeIdentities(snapshot))
            {
                return Result.Error<AgeRecipient>("An age identity file must contain native key material.");
            }

            using var tool = await _runner.Run(new ToolRequest(_keygen, ["-y"], standardInput: snapshot), cancellationToken).ConfigureAwait(false);
            return tool.ExitCode == 0 ? ParseRecipients(tool.StandardOutput.AsSpan()) : InspectionFailed();
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or TimeoutException or UnauthorizedAccessException)
        {
            return InspectionFailed();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(snapshot);
        }
    }

    private static bool HasNativeIdentities(ReadOnlySpan<byte> input)
    {
        var found = false;
        foreach (var range in input.Split((byte)'\n'))
        {
            var line = input[range].TrimEnd((byte)'\r');
            if (line.IsEmpty || line[0] == '#')
            {
                continue;
            }

            if (!line.StartsWith("AGE-SECRET-KEY-"u8))
            {
                return false;
            }

            found = true;
        }

        return found;
    }

    private static Result<AgeRecipient> ParseRecipients(ReadOnlySpan<byte> output)
    {
        AgeRecipient? recipient = null;
        foreach (var range in output.Split((byte)'\n'))
        {
            var line = output[range].TrimEnd((byte)'\r');
            if (line.IsEmpty)
            {
                continue;
            }

            if (line.Length > AgeRecipient.MaxLength || !line.StartsWith("age1"u8))
            {
                return InspectionFailed();
            }

            var parsed = AgeRecipient.Create(Encoding.UTF8.GetString(line));
            if (parsed.IsFailure || parsed.Value.Kind == AgeRecipientKind.Plugin || (recipient is not null && !recipient.Equals(parsed.Value)))
            {
                return InspectionFailed();
            }

            recipient = parsed.Value;
        }

        return recipient is null ? InspectionFailed() : Result.Ok(recipient);
    }

    private static Result<AgeRecipient> InspectionFailed() => Result.Error<AgeRecipient>("Could not derive one distinct native age recipient.");
}
