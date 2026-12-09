using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>What one read of the appliance showed about its configuration, enough to decide every verb from data alone.</summary>
/// <param name="Valid">Whether the appliance's own check accepted the configuration it holds on disk.</param>
/// <param name="Http">The stored HTTP configurations.</param>
/// <param name="FilesInStep">Whether the supplied <c>configuration.yaml</c> already holds the declared region, or null when none was supplied.</param>
/// <param name="IngressStatus">The status of the published address, or null when none is declared.</param>
internal sealed record HomeAssistantConfigSnapshot(bool Valid, HomeAssistantHttpState Http, bool? FilesInStep, int? IngressStatus)
{
    /// <summary>The HTTP settings are not yet what is declared.</summary>
    internal const string HttpSettings = "http-settings";
    /// <summary>A staged trial waits to be confirmed.</summary>
    internal const string PromoteHttp = "promote-http";
    /// <summary>The supplied configuration.yaml lacks the declared region.</summary>
    internal const string ConfigurationFile = "configuration.yaml";
    /// <summary>The published address shows that the appliance does not serve the declared settings.</summary>
    internal const string Ingress = "ingress";

    /// <summary>Lists what is not yet true. A trial that already carries the declared settings only needs its confirmation.</summary>
    internal IReadOnlyList<string> Actions(JsonObject settings)
    {
        var actions = new List<string>();
        if (!HomeAssistantHttpStore.InStep(Http.Pending ?? Http.Stable, settings))
        {
            actions.Add(HttpSettings);
        }

        if (Http.Pending is not null)
        {
            actions.Add(PromoteHttp);
        }

        if (FilesInStep == false)
        {
            actions.Add(ConfigurationFile);
        }

        if (IngressStatus is { } status && !HomeAssistantIngress.Trusted(status))
        {
            actions.Add(Ingress);
        }

        return actions;
    }
}
