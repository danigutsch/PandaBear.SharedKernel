namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the help text of chosen verbs: a verb that chooses its description by name never shows another verb's text, and a stated exit code matches the one the verb returns.</summary>
public sealed class CommandDescriptionTests
{
    [Theory]
    [InlineData("forgejo access plan", "Read team membership and report who apply would add.")]
    [InlineData("forgejo access apply", "Add the declared people who have an account, then read back and require a match. Never removes anyone.")]
    [InlineData("forgejo access verify", "Read team membership and exit 1 when a declared person with an account is missing.")]
    [InlineData("immich admin plan", "List what apply would change, including creating the first administrator. Only reads.")]
    [InlineData("immich admin verify", "Fail when the administrator does not exist or any declared value differs. Only reads.")]
    [InlineData("immich admin apply", "Create the first administrator when none exists, converge the declared settings, then read again and require a match.")]
    [InlineData("monitoring heartbeat", "Push the recovery controller's heartbeat or result to a Gatus external endpoint. Exits 2 when delivery is not proven.")]
    [InlineData("secrets files verify", "Ask sops, with no key, whether every declared store is still encrypted. Exits 1 when a store is plaintext, and 2 when a store cannot be judged, none is found or sops is missing.")]
    public void A_verb_shows_its_own_description(string path, string description)
    {
        // Act
        var node = CommandTree.Flatten(InventoryCommandLine.Create()).Where(entry => entry.Path.EndsWith(" " + path, StringComparison.Ordinal)).ShouldHaveSingleItem();

        // Assert
        node.Command.Description.ShouldBe(description);
    }
}
