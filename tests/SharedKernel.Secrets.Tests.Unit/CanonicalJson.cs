using System.Text.Json.Nodes;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Writes JSON text in one canonical spelling, so documents compare by content and property order rather than by escaping.</summary>
internal static class CanonicalJson
{
    /// <summary>Returns <paramref name="json"/> as the JSON serializer writes it.</summary>
    public static string Of(string json) => JsonNode.Parse(json).ShouldNotBeNull().ToJsonString();
}
