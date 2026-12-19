namespace SharedKernel.AI.Agents;

/// <summary>Names the telemetry of this package.</summary>
public static class AgentTelemetry
{
    /// <summary>The name of the activity source and the meter. They follow the OpenTelemetry conventions for generative AI and never carry prompts, answers or tool arguments.</summary>
    public const string SourceName = "SharedKernel.AI.Agents";
}
