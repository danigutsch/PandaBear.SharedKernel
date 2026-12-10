using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Completes the startup wizard, resuming where an interrupted run stopped.</summary>
internal sealed class JellyfinWizardRunner(JellyfinApi api, JellyfinSite site, string password)
{
    private const string UserStep = "Startup/User";
    private const string ConfigurationStep = "Startup/Configuration";

    /// <summary>The four steps in order, the one that can be refused first. Every one is a POST, including the one that carries no body: a GET to <c>/Startup/Complete</c> is answered with 405 after the administrator already exists.</summary>
    internal static readonly string[] Steps = [UserStep, ConfigurationStep, "Startup/RemoteAccess", "Startup/Complete"];

    /// <summary>Runs the steps. The password travels in a request body and is never logged.</summary>
    /// <remarks>
    /// The wizard is a one-way door. The user step is accepted once: a second one is answered with 403, so it goes first and nothing is written before it can be refused.
    /// A run interrupted after it is resumed only when the declared administrator already signs in. A wizard whose server name somebody else already set is refused before the first write;
    /// a foreign configuration that left the server name empty cannot be told from a fresh one.
    /// </remarks>
    /// <param name="ct">Cancels the requests.</param>
    /// <exception cref="InvalidDataException">The wizard was started by another administrator.</exception>
    internal async Task Run(CancellationToken ct)
    {
        var resume = await api.SignIn(site.Administrator.Name, password, ct).ConfigureAwait(false) is not null;
        if (!resume && await api.Send(HttpMethod.Get, ConfigurationStep, null, null, ct).ConfigureAwait(false) is JsonObject { } found
            && found["ServerName"] is JsonValue name && name.TryGetValue<string>(out var existing) && existing.Length > 0
            && existing != (string?)site.Wizard.Configuration["ServerName"])
        {
            throw new InvalidDataException("The startup wizard was started by another administrator, so it was not completed.");
        }

        foreach (var step in Steps.Where(step => !resume || step != UserStep))
        {
            try
            {
                await api.Send(HttpMethod.Post, step, null, Body(step), ct).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (step == UserStep && ex.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new InvalidDataException("The startup wizard was started by another administrator, so it was not completed.");
            }
        }
    }

    private JsonObject? Body(string step) => step switch
    {
        ConfigurationStep => (JsonObject)site.Wizard.Configuration.DeepClone(),
        UserStep => new JsonObject { ["Name"] = site.Administrator.Name, ["Password"] = password },
        "Startup/RemoteAccess" => (JsonObject)site.Wizard.RemoteAccess.DeepClone(),
        _ => null
    };
}
