using System.Runtime.CompilerServices;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Asks for the text of conversations in traces, as the settings of a machine can do. Agents must not follow it.</summary>
internal static class ContentCapture
{
    /// <summary>Sets the variable. The libraries read it only once, before the first test.</summary>
    [ModuleInitializer]
    internal static void Request() => Environment.SetEnvironmentVariable("OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT", "true");
}
