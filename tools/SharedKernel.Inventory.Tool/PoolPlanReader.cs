using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads and fully validates a version 1 pool plan document before any decision is made.</summary>
internal static class PoolPlanReader
{
    /// <summary>Turns the document into typed declarations and observations.</summary>
    /// <exception cref="FormatException">A member is missing, unknown or malformed, or the observations contradict each other.</exception>
    internal static PoolPlanInput Read(JsonNode? root)
    {
        var document = PoolPlanFields.Record(root, "The pool plan input", ["version", "pool", "disks", "pools", "importable"], []);
        var version = PolicyNodes.Get(document, "version");
        if (PolicyNodes.Kind(version) != JsonValueKind.Number || PolicyNodes.Number(version) != 1)
        {
            throw new FormatException("The pool plan input must declare version 1.");
        }

        var pool = PoolPlanFields.Record(document["pool"], "The pool", ["name", "topology"], ["guid", "recreate"]);
        var name = PoolPlanFields.Text(pool, "name", "The pool");
        var guid = PoolPlanFields.Guid(pool, "guid", "The pool");
        var recreate = pool.ContainsKey("recreate") && PoolPlanFields.Flag(pool, "recreate", "The pool");
        if (recreate && guid is null)
        {
            throw new FormatException("The pool declares 'recreate' without the 'guid' it replaces.");
        }

        var vdevs = PoolPlanDeclaration.Read(PolicyNodes.Get(pool, "topology"));
        var disks = PoolPlanObservations.Disks(document);
        var live = PoolPlanObservations.Live(document);
        var importable = PoolPlanObservations.Importable(document);
        return new PoolPlanInput(name, guid, recreate, vdevs, disks, live, importable);
    }
}
