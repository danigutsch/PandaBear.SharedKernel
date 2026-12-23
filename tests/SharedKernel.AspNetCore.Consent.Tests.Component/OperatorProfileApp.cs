using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Starts a site whose operator profile comes from settings, and reads the profile it registered.</summary>
internal static class OperatorProfileApp
{
    /// <summary>Gets the settings of a complete profile with every section.</summary>
    /// <returns>The settings by key below the section.</returns>
    public static Dictionary<string, string?> Complete() => new(StringComparer.Ordinal)
    {
        ["LegalName"] = "Example Tours Ltd",
        ["PostalAddress"] = "1 Example Street, Exampletown",
        ["Email"] = "privacy@tours.example",
        ["ServerLogRetention"] = "30.00:00:00",
        ["Regions:0"] = "Northland",
        ["Regimes:0"] = "Gdpr",
        ["Regimes:1"] = "lgpd",
        ["Identification:0:Label"] = "Company number",
        ["Identification:0:Value"] = "12345",
        ["Identification:1:Label"] = "Share capital",
        ["Identification:1:Value"] = "1000",
        ["DataProtectionOfficer:Name"] = "Example Officer",
        ["DataProtectionOfficer:Email"] = "officer@tours.example",
        ["Representative:Name"] = "Example Representative Ltd",
        ["Representative:PostalAddress"] = "2 Example Street, Exampletown",
        ["Representative:Email"] = "representative@tours.example",
        ["SupervisoryAuthorities:0:Name"] = "Example Authority",
        ["SupervisoryAuthorities:0:ComplaintAddress"] = "https://authority.example/complaints",
        ["SupervisoryAuthorities:0:Region"] = "Northland",
        ["LegalBases:0:Feature"] = "Counter",
        ["LegalBases:0:Basis"] = "LegitimateInterests",
        ["LegalBases:0:Interest"] = "Knowing which pages are read",
        ["LegalBases:1:Feature"] = "Booking",
        ["LegalBases:1:Basis"] = "contract",
        ["Localized:pt:PostalAddress"] = "Rua Exemplo 1",
        ["Localized:pt:Identification:0:Label"] = "Número da empresa",
        ["Localized:pt:Retention:0:Label"] = "Pedidos de reserva",
        ["Localized:pt-BR:Identification:0:Label"] = "Número da empresa no Brasil",
        ["Localized:pt-BR:LegalBases:0:Interest"] = "Saber quais páginas são lidas",
        ["Localized:pt-BR:SupervisoryAuthorities:0:ComplaintAddress"] = "https://authority.example/pt",
        ["Retention:0:Label"] = "Booking requests",
        ["Retention:0:Period"] = "365.00:00:00",
        ["Transfers:0:Processor"] = "Example Mailer",
        ["Transfers:0:Safeguard"] = "StandardContractualClauses",
        ["Transfers:0:CopyAddress"] = "https://tours.example/clauses",
    };

    /// <summary>Starts the site, then stops it.</summary>
    /// <param name="settings">The settings by key below the section.</param>
    /// <param name="environment">The environment name.</param>
    /// <param name="declarations">The declarations of the active features.</param>
    /// <returns>The profile that the site registered.</returns>
    public static async Task<OperatorProfile> Start(Dictionary<string, string?> settings, string environment = "Production", params ProcessingDeclaration[] declarations)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            Args = ["--hostBuilder:reloadConfigOnChange=false"],
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(settings.Select(pair => KeyValuePair.Create($"OperatorProfile:{pair.Key}", pair.Value)));
        foreach (var declaration in declarations)
        {
            builder.Services.AddProcessingDeclaration(declaration);
        }

        builder.AddOperatorProfile().AddOperatorProfile();
        await using var app = builder.Build();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app.Services.GetRequiredService<OperatorProfile>();
    }
}
