using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>
/// Everything that a preview shows, with a hash of it. Applying needs the hash of the preview that the person read, so a
/// commit, destination, base, committer or key that changed after the preview is refused.
/// </summary>
/// <param name="command">The name of the command, so that the value of one command does not apply another.</param>
/// <param name="summary">What the run does, in one line.</param>
/// <param name="details">The labels and values that the signature or the push covers, in a fixed order.</param>
/// <param name="message">The message of the signed commit.</param>
/// <param name="warning">What the run could not check, or <see langword="null"/>. It is hashed as a last detail with its own label.</param>
internal sealed class SigningReview(string command, string summary, (string Label, string Value)[] details, string message, string? warning = null)
{
    private const string Scheme = "signing-review-1";
    private const string WarningLabel = "warning";
    private const int ValueLength = 64;

    /// <summary>
    /// Gets the lowercase hexadecimal SHA-256 of the scheme, the command, the summary, each label and value, and the message.
    /// Every field is its number of UTF-8 bytes in decimal digits, a colon, and the bytes, so no two lists have the same encoding.
    /// </summary>
    public string Value { get; } = Hash(
        [Scheme, command, summary, .. (warning is null ? details : [.. details, (WarningLabel, warning)]).SelectMany(static detail => (string[])[detail.Label, detail.Value]), message]);

    /// <summary>Refuses a missing value when the run applies, and one that is not a complete SHA-256.</summary>
    /// <exception cref="InvalidOperationException">The value cannot be compared.</exception>
    public static void RequireComplete(bool apply, string? review)
    {
        if (review is null ? apply : review.Length != ValueLength || !review.All(char.IsAsciiHexDigit))
        {
            throw new InvalidOperationException("Name the complete value on the review line of the preview, which has 64 hexadecimal digits.");
        }
    }

    /// <summary>Refuses a run that would do something else than the preview showed.</summary>
    /// <param name="review">The value that the person read, or <see langword="null"/> for a preview.</param>
    /// <exception cref="InvalidOperationException">The value belongs to another preview.</exception>
    public void RequireReviewed(string? review)
    {
        if (review is not null && !review.Equals(Value, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The review value does not match: a commit, the base, the destination, the committer or the key is not what the preview showed. "
                + "Nothing was signed or pushed. Run the preview again and review it.");
        }
    }

    /// <summary>Writes what the run does, and then the warning. A preview ends with the line that has the value.</summary>
    public async Task Write(TextWriter output, bool apply, CancellationToken cancellationToken)
    {
        await SigningPreview.Write(output, (apply ? string.Empty : "preview: ") + summary, details, message, cancellationToken).ConfigureAwait(false);
        if (warning is not null)
        {
            await output.WriteLineAsync($"{WarningLabel}: {SigningRefusal.Escape(warning)}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (!apply)
        {
            await output.WriteLineAsync($"review: {Value}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static string Hash(string[] fields)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var bytes in fields.Select(Encoding.UTF8.GetBytes))
        {
            hash.AppendData(Encoding.ASCII.GetBytes(bytes.Length.ToString(CultureInfo.InvariantCulture) + ":"));
            hash.AppendData(bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
