namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>List helpers for the fake server.</summary>
internal static class FakeJellyfinLists
{
    /// <summary>Adds an item to a list and returns it.</summary>
    internal static T AddAndReturn<T>(this List<T> list, T item)
    {
        list.Add(item);
        return item;
    }
}
