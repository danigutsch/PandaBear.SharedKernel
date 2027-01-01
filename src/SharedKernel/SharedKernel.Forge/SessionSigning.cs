using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>
/// Gives a <c>git</c> run the signing key that the session of the caller selects with <c>GIT_CONFIG_COUNT</c>, such as the
/// session of a coding agent that has a key of its own.
/// </summary>
internal static class SessionSigning
{
    private const string Count = "GIT_CONFIG_COUNT";

    // WHY: only the choice of the key. Every other setting, such as a program, a hook directory or another remote, stays
    // removed, because it could redirect a run that holds the token of the forge.
    private static readonly string[] Settings = ["gpg.format", "user.signingkey"];

    /// <summary>Adds the signing settings of the session to <paramref name="start"/>, which holds no <c>GIT_CONFIG_*</c> variable.</summary>
    /// <param name="start">The start information of a <c>git</c> run.</param>
    /// <param name="readVariable">Reads an environment variable of the caller.</param>
    /// <exception cref="GitCommandException">The variables of the session cannot be read. The message never holds a value.</exception>
    public static void Apply(ProcessStartInfo start, Func<string, string?> readVariable)
    {
        var declared = readVariable(Count);
        if (string.IsNullOrEmpty(declared))
        {
            return;
        }

        // WHY: an error and not a run without the settings, which would sign with the key of the person who owns the account.
        if (!int.TryParse(declared, NumberStyles.None, CultureInfo.InvariantCulture, out var count))
        {
            throw new GitCommandException($"{Count} is not a number, so the signing key of this session is unknown.");
        }

        var kept = 0;
        for (var index = 0; index < count; index++)
        {
            var key = Read(Key(index));
            var value = Read(Value(index));
            if (Settings.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                start.Environment[Key(kept)] = key;
                start.Environment[Value(kept)] = value;
                kept++;
            }
        }

        if (kept > 0)
        {
            start.Environment[Count] = kept.ToString(CultureInfo.InvariantCulture);
        }

        string Read(string name) =>
            readVariable(name) ?? throw new GitCommandException($"{Count} announces {name}, which is not set, so the signing key of this session is unknown.");
    }

    private static string Key(int index) => string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_KEY_{index}");

    private static string Value(int index) => string.Create(CultureInfo.InvariantCulture, $"GIT_CONFIG_VALUE_{index}");
}
