namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Builds the identity settings of each declaration case.</summary>
internal static class AuthentikPolicies
{
    private static readonly ServicePassword Signing = new("signer", "account.sops.yaml#signing");
    private static readonly AuthentikBinding Admin = new("AK_ADMIN_PASSWORD", new("id-admin", "account.sops.yaml#password"));
    private static readonly AuthentikBinding Token = new("AK_ADMIN_TOKEN", new("id-token", "account.sops.yaml#token"));
    private static readonly AuthentikApplication Client = new("notebook", "notes", new Uri("https://client.example.test/return"));
    private static readonly AuthentikBlueprint Blueprint = new("identity/lab.yaml", new string('a', 64));

    /// <summary>Returns valid settings with the one fault that the scenario names, if any.</summary>
    /// <param name="scenario">The name of the case.</param>
    public static AuthentikConfiguration Create(string scenario)
    {
        var variable = scenario switch
        {
            "variable-name" => "AUTHENTIK_SECRET_KEY",
            "variable-short" => "AK_",
            "variable-case" => "AK_bad",
            "reserved" => "AK_ADMIN_EMAIL",
            _ => Token.Variable
        };
        var binding = Token with { Variable = variable, Password = scenario == "same-secret" ? Token.Password with { Secret = Signing.Secret } : Token.Password };
        var file = scenario switch
        {
            "blueprint-path" => Blueprint with { Path = "../other.yaml" },
            "blueprint-digest" => Blueprint with { Sha256 = "abc" },
            _ => Blueprint
        };
        var app = scenario == "callback" ? Client with { RedirectUri = new Uri("http://client.example.test/return") } : Client;
        return new AuthentikConfiguration(scenario == "email" ? "none" : "owner@example.test", scenario == "username" ? " " : "operator-example", Signing,
            scenario == "missing-token" ? [Admin] : [Admin, binding], scenario == "absent-blueprint" ? [] : scenario == "duplicate-file" ? [file, file] : [file],
            scenario == "no-client" ? [] : scenario == "duplicate-client" ? [app, app] : [app]);
    }
}
