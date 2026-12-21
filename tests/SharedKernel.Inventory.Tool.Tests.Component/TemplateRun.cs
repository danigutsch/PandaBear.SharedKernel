namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Expands a declaration text inside the custody of a synthetic store and spells the result as JSON.</summary>
internal static class TemplateRun
{
    /// <summary>Gets a template that lists the usernames of the whole roster.</summary>
    public const string Everyone = "names:\n  each:\n    from:\n      secret: people.sops.yaml#people\n    as: \"{username}\"\n";

    /// <summary>Seeds the roster files, expands <paramref name="text"/> and returns the expanded document as JSON.</summary>
    public static async Task<string> Json(CustodyStore store, string text)
    {
        RosterSite.Seed(store);
        var prepared = await store.Prepare();
        using var scope = prepared.Enter();
        var builder = new System.Text.StringBuilder();
        TemplateData.Write(builder, TemplateData.From(SiteYaml.Read(text)));
        return builder.ToString();
    }

    /// <summary>Expands a declaration over a store that holds <paramref name="people"/> as <c>people.sops.yaml</c>, entering the custody for the credentials document.</summary>
    public static async Task<string> Expand(CustodyStore store, string people, string declaration, string credentials = "version: 1\n")
    {
        store.Write("people.sops.yaml", people + "\n");
        var prepared = await store.Prepare(credentials);
        using var scope = prepared.Enter();
        var builder = new System.Text.StringBuilder();
        TemplateData.Write(builder, TemplateData.From(SiteYaml.Read(declaration)));
        return builder.ToString();
    }

    /// <summary>Expands <paramref name="text"/> without any custody, as a command run without the credentials option would.</summary>
    public static string JsonWithoutCustody(string text)
    {
        var builder = new System.Text.StringBuilder();
        TemplateData.Write(builder, TemplateData.From(SiteYaml.Read(text)));
        return builder.ToString();
    }
}
