using System.Text.Json.Nodes;
using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Writes the configuration file of the gateway. LiteLLM reads YAML, and every JSON document is one. Addresses and keys stay in environment variables.</summary>
internal static class LiteLlmConfigurationFile
{
    /// <summary>The directory of the file in the container.</summary>
    internal const string Directory = "/etc/litellm";

    /// <summary>The name of the file.</summary>
    internal const string Name = "config.json";

    /// <summary>The name of the variable with the key of the gateway.</summary>
    internal const string KeyVariable = "LITELLM_MASTER_KEY";

    private const string FromEnvironment = "os.environ/";

    /// <summary>Returns the name of the variable with the address of a model.</summary>
    internal static string AddressVariable(int number) => $"MODEL_{number}_ADDRESS";

    /// <summary>Returns the name of the variable with the key for a model.</summary>
    internal static string ModelKeyVariable(int number) => $"MODEL_{number}_KEY";

    /// <summary>Creates the text of the file.</summary>
    internal static string Create(LiteLlmResource resource) => new JsonObject
    {
        ["model_list"] = new JsonArray([.. resource.Models.Index().Select(static entry => Describe(entry.Index + 1, entry.Item))]),
        ["general_settings"] = new JsonObject { ["master_key"] = FromEnvironment + KeyVariable },
    }.ToJsonString();

    private static JsonObject Describe(int number, LiteLlmModel model) => new()
    {
        ["model_name"] = model.Name,
        ["litellm_params"] = new JsonObject
        {
            ["model"] = "openai/" + model.ServerName,
            ["api_base"] = FromEnvironment + AddressVariable(number),

            // Without a key LiteLLM refuses to start a request, also for a server that needs none.
            ["api_key"] = model.Key is null ? "none" : FromEnvironment + ModelKeyVariable(number),
        },

        // Requests in this format stay in it. Otherwise LiteLLM can translate them to chat completions.
        ["model_info"] = new JsonObject { ["supported_endpoints"] = new JsonArray("/v1/responses") },
    };
}
