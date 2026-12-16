namespace SharedKernel.Documentation;

/// <summary>A representative table and its classifications in the data ownership catalog.</summary>
/// <param name="Schema">The PostgreSQL schema.</param>
/// <param name="Name">The PostgreSQL table name.</param>
/// <param name="Role">The table's persistence role.</param>
/// <param name="DataClasses">The data handling classes that the table represents.</param>
internal sealed record DataOwnershipCatalogTable(string Schema, string Name, string Role, string[] DataClasses);
