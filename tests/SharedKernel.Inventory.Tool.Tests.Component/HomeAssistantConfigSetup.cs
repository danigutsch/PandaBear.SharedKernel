using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Prepares the declared configuration directory and the declarations that name it.</summary>
internal static class HomeAssistantConfigSetup
{
    /// <summary>The stock configuration of a fresh appliance.</summary>
    internal const string Stock = "# Loads default set of integrations. Do not remove.\ndefault_config:\n";

    /// <summary>Writes the two declared files into the fixture's configuration directory.</summary>
    internal static async Task Files(HomeAssistantApplianceFixture f, string http = HomeAssistantApplianceFixture.HttpYaml, string? recorder = HomeAssistantApplianceFixture.RecorderYaml)
    {
        Directory.CreateDirectory(f.ConfigDirectory);
        await File.WriteAllTextAsync(Path.Join(f.ConfigDirectory, "http.yaml"), http, TestContext.Current.CancellationToken);
        if (recorder is not null)
        {
            await File.WriteAllTextAsync(Path.Join(f.ConfigDirectory, "recorder.yaml"), recorder, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Builds a declaration with the configuration section and a published address that this fixture's appliance answers.</summary>
    internal static string Declaration(HomeAssistantApplianceFixture f, bool ingress = true)
    {
        var section = HomeAssistantApplianceFixture.ConfigurationSection;
        section = ingress ? section.Replace("INGRESS", f.Appliance.Endpoint + "/ingress/", StringComparison.Ordinal) : section.Replace("\n  ingress: INGRESS", string.Empty, StringComparison.Ordinal);
        return f.Declaration(people: null, camera: null, extra: section);
    }

    /// <summary>Makes the appliance hold and serve the declared HTTP settings, as it does after a delivery.</summary>
    internal static void InStep(FakeHomeAssistantCore core)
    {
        core.Stable = JsonNode.Parse("""{"server_port":8123,"use_x_forwarded_for":true,"trusted_proxies":["192.0.2.34/32"],"created_at":"x","error":null,"error_message":null}""")!.AsObject();
        core.Active = core.Stable.DeepClone().AsObject();
    }

    /// <summary>Writes a copy of the appliance's configuration.yaml and returns its path.</summary>
    internal static async Task<string> Appliance(HomeAssistantApplianceFixture f, string text)
    {
        var path = f.Scratch("appliance-configuration.yaml");
        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);
        return path;
    }
}
