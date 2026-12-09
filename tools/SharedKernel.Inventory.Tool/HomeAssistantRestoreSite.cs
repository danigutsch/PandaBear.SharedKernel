using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The backup location that a restore drill writes to and then looks for.</summary>
/// <param name="AgentId">Identifier of the appliance's own storage, such as <c>hassio.local</c>; never the location the archive came from.</param>
internal sealed record HomeAssistantRestoreSite(string AgentId)
{
    /// <summary>Reads the agent and requires the <c>integration.name</c> spelling that the appliance uses.</summary>
    /// <exception cref="FormatException">The agent is missing or unusable.</exception>
    internal static HomeAssistantRestoreSite Read(YamlValue value)
    {
        var agent = Text(Fields(value, "agentId")["agentId"]);
        var dot = agent.IndexOf('.', StringComparison.Ordinal);
        return agent.Length <= 128 && dot > 0 && dot < agent.Length - 1 && agent.IndexOf('.', dot + 1, StringComparison.Ordinal) < 0 && agent.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.')
            ? new(agent) : throw new FormatException("Invalid Home Assistant restore declaration.");
    }
}
