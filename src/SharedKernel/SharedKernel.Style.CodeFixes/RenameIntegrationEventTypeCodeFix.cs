using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.CodeFixes;

namespace SharedKernel.Style.CodeFixes;

/// <summary>
/// Registers the <c>SKSTYLE022</c> fix that renames an integration event type to end with <c>IntegrationEvent</c>.
/// </summary>
internal static class RenameIntegrationEventTypeCodeFix
{
    private const string EventSuffix = "Event";
    private const string IntegrationEventSuffix = "IntegrationEvent";

    /// <summary>
    /// Registers the rename for one <c>SKSTYLE022</c> diagnostic when the new name is free.
    /// </summary>
    public static async Task Register(CodeFixContext context, Diagnostic diagnostic)
    {
        await TopLevelTypeRename.Register(context, diagnostic, CreateName, "RenameIntegrationEventType").ConfigureAwait(false);
    }

    /// <summary>
    /// Appends the suffix, replacing a trailing <c>Event</c> so <c>OrderPlacedEvent</c> becomes <c>OrderPlacedIntegrationEvent</c>.
    /// </summary>
    private static string CreateName(string name)
    {
        var stem = name.EndsWith(EventSuffix, StringComparison.Ordinal)
            ? name.Substring(0, name.Length - EventSuffix.Length)
            : name;
        return stem + IntegrationEventSuffix;
    }
}
