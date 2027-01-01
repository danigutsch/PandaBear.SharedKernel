using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Documentation;

/// <summary>Reads a JSON data ownership catalog, checks its references, and turns it into a diagram.</summary>
internal static class DataOwnershipCatalogDiagram
{
    /// <summary>Loads the catalog at <paramref name="sourcePath"/>, relative to <paramref name="rootPath"/>.</summary>
    /// <exception cref="InvalidOperationException">The catalog is missing, unreadable, or inconsistent.</exception>
    public static DataOwnershipDiagram Load(string rootPath, string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new InvalidOperationException("A data-ownership block requires sourcePath, the JSON catalog.");
        }

        DataOwnershipCatalog? catalog;
        try
        {
            catalog = JsonSerializer.Deserialize(
                BoundedReader.ReadAllText(Path.Combine(rootPath, sourcePath), BoundedReader.TextFileLimit), DataOwnershipCatalogJsonContext.Default.DataOwnershipCatalog);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"The data ownership catalog {sourcePath} is not valid: {exception.Message}", exception);
        }

        if (catalog is null)
        {
            throw new InvalidOperationException($"Missing data ownership catalog in {sourcePath}.");
        }

        Validate(catalog);
        return new DataOwnershipDiagram(
            [.. catalog.Boundaries.Select(boundary => new DataOwnershipBoundary(boundary.Key, boundary.Value))],
            [.. catalog.Services.Select(service => new DataOwnershipNode(service.Id, service.Boundary,
                [service.Label, $"Audience: {string.Join(", ", service.Audiences.Order(StringComparer.Ordinal))}", catalog.Lifecycle[service.State]]))],
            [.. catalog.Stores.Select(store => new DataOwnershipNode(store.Id, store.Boundary, [.. StoreLabels(catalog, store)]))],
            [.. catalog.Stores.SelectMany(store => store.Consumers.Select(consumer => new DataOwnershipAccess(consumer, store.Id, store.Access)))]);
    }

    private static void Validate(DataOwnershipCatalog catalog)
    {
        if (catalog.SchemaVersion != 1)
        {
            throw new InvalidOperationException($"Unrecognized data ownership schema version {catalog.SchemaVersion}.");
        }

        var nodeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var service in catalog.Services)
        {
            ValidateNode(catalog, nodeIds, service.Id, service.Boundary, service.State);
            if (service.Audiences.Any(audience => !catalog.Boundaries.ContainsKey(audience)))
            {
                throw new InvalidOperationException($"An unknown audience is assigned to '{service.Id}'.");
            }
        }

        var serviceIds = nodeIds.ToHashSet(StringComparer.Ordinal);
        foreach (var store in catalog.Stores)
        {
            ValidateNode(catalog, nodeIds, store.Id, store.Boundary, store.State);
            if (store.Consumers.Any(consumer => !serviceIds.Contains(consumer)))
            {
                throw new InvalidOperationException($"An unknown application consumes store '{store.Id}'.");
            }

            foreach (var table in store.Tables)
            {
                if (!catalog.TableRoles.ContainsKey(table.Role)
                    || table.DataClasses.Any(dataClass => !catalog.DataClasses.ContainsKey(dataClass)))
                {
                    throw new InvalidOperationException($"Unknown role or data class for '{store.Id}/{table.Schema}.{table.Name}'.");
                }
            }
        }
    }

    private static void ValidateNode(DataOwnershipCatalog catalog, HashSet<string> nodeIds, string id, string boundary, string state)
    {
        if (!nodeIds.Add(id) || !catalog.Boundaries.ContainsKey(boundary) || !catalog.Lifecycle.ContainsKey(state))
        {
            throw new InvalidOperationException($"Duplicate identifier, unknown trust boundary or unknown state for data ownership node '{id}'.");
        }
    }

    private static IEnumerable<string> StoreLabels(DataOwnershipCatalog catalog, DataOwnershipCatalogStore store)
    {
        yield return store.DbContext ?? store.Id;
        yield return $"{store.Owner}, {store.Database}, {catalog.Lifecycle[store.State]}";
        foreach (var table in store.Tables.OrderBy(table => table.Schema, StringComparer.Ordinal)
            .ThenBy(table => table.Name, StringComparer.Ordinal))
        {
            var dataClasses = table.DataClasses.Order(StringComparer.Ordinal).Select(dataClass => catalog.DataClasses[dataClass]);
            yield return $"{table.Schema}.{table.Name}, {catalog.TableRoles[table.Role]}, {string.Join(", ", dataClasses)}";
        }
    }
}
