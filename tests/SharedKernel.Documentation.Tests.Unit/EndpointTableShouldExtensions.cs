namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Assertions on the generated endpoint route table.</summary>
internal static class EndpointTableShouldExtensions
{
    /// <summary>Verifies that the maintenance timeline row keeps the source classification: no audience and no declared authorization.</summary>
    /// <param name="table">The generated Markdown document.</param>
    public static void ShouldDeclareNoAuthorization(this string table)
    {
        table.ShouldContain("| GetDocumentMaintenanceTimeline | unspecified | not declared |", StringComparison.Ordinal);
    }
}
