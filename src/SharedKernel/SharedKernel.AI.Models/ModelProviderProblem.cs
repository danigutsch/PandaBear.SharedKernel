namespace SharedKernel.AI.Models;

/// <summary>What is missing or wrong in <see cref="ModelProviderSettings"/>.</summary>
public enum ModelProviderProblem
{
    /// <summary>The provider needs an address.</summary>
    AddressMissing,

    /// <summary>The address is not absolute, or has a user name, a query or a fragment.</summary>
    AddressInvalid,

    /// <summary>The address does not use HTTPS. Only Ollama can use HTTP.</summary>
    AddressNotSecure,

    /// <summary>The address is not on this machine. Ollama elsewhere can be the cloud of Ollama, so it has to be set up as a custom provider.</summary>
    AddressNotLocal,

    /// <summary>The provider needs a key.</summary>
    KeyMissing,

    /// <summary>The key has characters that cannot be sent in a header.</summary>
    KeyInvalid,

    /// <summary>The account is not the 32 hexadecimal digits that Cloudflare gives it.</summary>
    AccountInvalid,

    /// <summary>The provider needs at least one declared model.</summary>
    ModelsMissing,

    /// <summary>The time limit is not between zero and one day.</summary>
    TimeoutInvalid,
}
