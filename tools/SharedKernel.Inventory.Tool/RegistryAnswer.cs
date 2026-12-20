namespace SharedKernel.Inventory.Tool;

/// <summary>The result of asking a registry which digest a tag serves.</summary>
/// <param name="Outcome">What the request came to.</param>
/// <param name="Detail">The digest when served, the HTTP status when gone or denied, otherwise the reason.</param>
internal sealed record RegistryAnswer(RegistryOutcome Outcome, string Detail)
{
    /// <summary>Creates the answer of a registry that served <paramref name="digest"/>.</summary>
    public static RegistryAnswer Served(string digest) => new(RegistryOutcome.Served, digest);

    /// <summary>Creates the answer for an HTTP status that is not success: a missing tag is gone, a refused reader is denied, and any other status cannot be used.</summary>
    public static RegistryAnswer Refused(int status)
    {
        var text = status.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return status switch
        {
            404 or 410 => new(RegistryOutcome.Gone, text),
            401 or 403 => new(RegistryOutcome.Denied, text),
            _ => Unusable($"the registry answered {text}")
        };
    }

    /// <summary>Creates the answer of a registry that did not answer.</summary>
    public static RegistryAnswer Unreachable() => new(RegistryOutcome.Unreachable, "no answer within the deadline, or the connection failed");

    /// <summary>Creates the answer that cannot be used, with the reason.</summary>
    public static RegistryAnswer Unusable(string reason) => new(RegistryOutcome.Unusable, reason);
}
