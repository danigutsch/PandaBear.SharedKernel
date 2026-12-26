namespace SharedKernel.Workstation;

/// <summary>The dconf keys that an account has.</summary>
/// <param name="settings">
/// The values by key, such as <c>/org/example/theme</c> with <c>'dark'</c>. A value is GVariant text in the form that <c>dconf read</c>
/// prints. It is not a secret: plans and messages show it.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
public sealed class DconfDeclaration(IReadOnlyDictionary<string, string> settings)
{
    /// <summary>Gets the values by key.</summary>
    public IReadOnlyDictionary<string, string> Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (Settings.Count == 0)
            {
                return "settings must have at least one key.";
            }

            if (Settings.Keys.Any(static key => !IsKey(key)))
            {
                return "settings must have keys such as /org/example/key, which start with / and do not end with it.";
            }

            var wrong = Settings.FirstOrDefault(static setting => !GVariantText.IsValid(setting.Value)).Key;
            return wrong is null ? null : $"settings.{wrong} must be one value in the text form of GVariant, such as 'text' with its quotes, 5, or ['a', 'b'].";
        }
    }

    private static bool IsKey(string key) => key is ['/', .., not '/'] && !key.Contains("//", StringComparison.Ordinal) && !key.Any(char.IsControl);
}
