namespace SharedKernel.AI.Models;

/// <summary>How to reach a provider. This is a class and not a record, so that its text never shows the key.</summary>
/// <param name="id">A name for this provider that stays the same, such as the key of a database row.</param>
/// <param name="kind">The provider.</param>
public sealed class ModelProviderSettings(string id, ModelProviderKind kind)
{
    private const int AccountLength = 32;

    private static readonly TimeSpan LongestTimeout = TimeSpan.FromDays(1);

    /// <summary>Gets the name that stays the same.</summary>
    public string Id { get; } = id;

    /// <summary>Gets the provider.</summary>
    public ModelProviderKind Kind { get; } = kind;

    /// <summary>Gets where the API starts, including a version such as <c>/v1/</c>. Only custom providers and Ollama use it, and Ollama has to run on this machine.</summary>
    public Uri? Address { get; init; }

    /// <summary>Gets the key, which is sent as a bearer token.</summary>
    public string? Key { get; init; }

    /// <summary>Gets the Cloudflare account.</summary>
    public string? Account { get; init; }

    /// <summary>Gets a value indicating whether the Cloudflare account is on the free plan. A paid plan charges for what goes over the free allowance.</summary>
    public bool IsFreePlan { get; init; }

    /// <summary>Gets the format of a custom provider.</summary>
    public ModelFormat Format { get; init; }

    /// <summary>Gets the models of a custom provider.</summary>
    public IReadOnlyList<ModelOffer> Models { get; init; } = [];

    /// <summary>Gets how long one request can take, 5 minutes unless set and at most one day. Slow local models can need more.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Gets a value indicating whether the settings say where the provider is.</summary>
    internal bool HasOwnAddress => Kind is ModelProviderKind.Custom or ModelProviderKind.Ollama;

    /// <summary>Gets what decides how the provider answers. When a part of it changes, earlier failures say nothing any more.</summary>
    internal (string Id, ModelProviderKind Kind, Uri? Address, string? Key, string? Account, bool IsFreePlan, ModelFormat Format) Identity
        => (Id, Kind, Address, Key, Account, IsFreePlan, Format);

    /// <summary>Finds what is missing or wrong.</summary>
    /// <returns>The problems; none when the provider can be used.</returns>
    public IReadOnlyList<ModelProviderProblem> Problems()
    {
        var problems = new List<ModelProviderProblem>();
        if (HasOwnAddress && AddressProblem() is { } addressProblem)
        {
            problems.Add(addressProblem);
        }

        if (string.IsNullOrWhiteSpace(Key) && ModelProviderPreset.For(Kind).NeedsKey)
        {
            problems.Add(ModelProviderProblem.KeyMissing);
        }
        else if (Key is not null && !Key.All(letter => letter is > ' ' and <= '~'))
        {
            problems.Add(ModelProviderProblem.KeyInvalid);
        }

        if (Kind is ModelProviderKind.Cloudflare && (Account?.Length is not AccountLength || !Account.All(char.IsAsciiHexDigit)))
        {
            problems.Add(ModelProviderProblem.AccountInvalid);
        }

        if (Kind is ModelProviderKind.Custom && Models.Count is 0)
        {
            problems.Add(ModelProviderProblem.ModelsMissing);
        }

        if (Timeout <= TimeSpan.Zero || Timeout > LongestTimeout)
        {
            problems.Add(ModelProviderProblem.TimeoutInvalid);
        }

        return problems;
    }

    private ModelProviderProblem? AddressProblem()
    {
        if (Address is null)
        {
            return ModelProviderProblem.AddressMissing;
        }

        if (!Address.IsAbsoluteUri || Address.UserInfo.Length > 0 || Address.Query.Length > 0 || Address.Fragment.Length > 0)
        {
            return ModelProviderProblem.AddressInvalid;
        }

        if (Kind is ModelProviderKind.Ollama && !Address.IsLoopback)
        {
            return ModelProviderProblem.AddressNotLocal;
        }

        var isSecure = Address.Scheme == Uri.UriSchemeHttps || (Kind is ModelProviderKind.Ollama && Address.Scheme == Uri.UriSchemeHttp);
        return isSecure ? null : ModelProviderProblem.AddressNotSecure;
    }
}
