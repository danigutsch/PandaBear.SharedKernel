using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace SharedKernel.EntityFrameworkCore;

/// <summary>Compares the values of a key as the model compares them.</summary>
/// <param name="key">The key.</param>
internal sealed class KeyValuesComparer(IKey key) : IEqualityComparer<object?[]>
{
    private readonly ValueComparer[] comparers = [.. key.Properties.Select(static property => property.GetKeyValueComparer())];

    /// <inheritdoc />
    public bool Equals(object?[]? x, object?[]? y) =>
        x is not null && y is not null && comparers.Select((comparer, index) => comparer.Equals(x[index], y[index])).All(static same => same);

    /// <inheritdoc />
    public int GetHashCode(object?[] obj)
    {
        var hash = new HashCode();
        for (var index = 0; index < comparers.Length; index++)
        {
            hash.Add(comparers[index].GetHashCode(obj[index]!));
        }

        return hash.ToHashCode();
    }
}
