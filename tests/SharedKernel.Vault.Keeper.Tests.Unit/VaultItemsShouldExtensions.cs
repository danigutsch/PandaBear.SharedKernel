using SharedKernel.Vault.Model;

namespace SharedKernel.Vault.Keeper.Tests.Unit;

/// <summary>Assertions on the items a Keeper reader produced.</summary>
internal static class VaultItemsShouldExtensions
{
    /// <summary>Asserts that exactly one item carries <paramref name="name"/> and returns it.</summary>
    /// <param name="items">The items a reader produced.</param>
    /// <param name="name">The item name.</param>
    public static VaultItem ShouldHaveItemNamed(this IEnumerable<VaultItem> items, string name)
    {
        var all = items.ToArray();
        var named = all.Where(item => item.Name == name).ToArray();
        named.Length.ShouldBe(1, $"one item is named \"{name}\"; the names are: {string.Join(", ", all.Select(item => $"\"{item.Name}\""))}");
        return named[0];
    }
}
