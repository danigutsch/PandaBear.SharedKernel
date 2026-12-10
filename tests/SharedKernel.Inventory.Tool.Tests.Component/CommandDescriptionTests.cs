namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the help text of the verbs that choose their description by name, so that a verb never shows another verb's text.</summary>
public sealed class CommandDescriptionTests
{
    [Theory]
    [InlineData("forgejo access plan", "Read team membership and report who apply would add.")]
    [InlineData("forgejo access apply", "Add the declared people who have an account, then read back and require a match. Never removes anyone.")]
    [InlineData("forgejo access verify", "Read team membership and exit 1 when a declared person with an account is missing.")]
    [InlineData("immich admin plan", "List what apply would change, including creating the first administrator. Only reads.")]
    [InlineData("immich admin verify", "Fail when the administrator does not exist or any declared value differs. Only reads.")]
    [InlineData("immich admin apply", "Create the first administrator when none exists, converge the declared settings, then read again and require a match.")]
    public void A_verb_shows_its_own_description(string path, string description)
    {
        var node = CommandTree.Flatten(InventoryCommandLine.Create()).Where(entry => entry.Path.EndsWith(" " + path, StringComparison.Ordinal)).ShouldHaveSingleItem();

        node.Command.Description.ShouldBe(description);
    }
}
