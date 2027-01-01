namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Builds the document archive settings of each declaration case.</summary>
internal static class PaperlessSettingsFixture
{
    /// <summary>Returns valid settings with the one fault that is named, if any.</summary>
    /// <param name="fault">The name of the case.</param>
    public static PaperlessSettings Create(string fault)
    {
        var owner = new PaperlessOwner(fault == "user" ? "bad login" : "archivist", fault == "email" ? "absent" : "keeper@example.test", new("owner-key", "account.sops.yaml#owner"));
        string[] languages = fault switch { "missing-languages" => [], "repeat-languages" => ["eng", "eng"], "language" => ["EN2"], _ => ["eng", "por"] };
        var consumer = new PaperlessConsumer(fault == "polling" ? 0 : 45, fault == "stability" ? 0 : 15, fault == "workers" ? 0 : 2, fault == "threads" ? 0 : 2);
        return new PaperlessSettings(owner, new("signer", "account.sops.yaml#sign"), new("database-key", "account.sops.yaml#db"),
            fault == "no-oidc" ? null : new("federation", "account.sops.yaml#providers"), languages, consumer);
    }
}
