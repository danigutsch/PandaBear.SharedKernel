namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins that every command, option and argument of the tool explains itself and that every site option is required.</summary>
public sealed class CommandTreeTests
{
    [Fact]
    public void Every_command_of_the_tool_has_a_description()
    {
        // Act
        var undescribed = CommandTree.Flatten(InventoryCommandLine.Create()).Where(static node => string.IsNullOrWhiteSpace(node.Command.Description)).Select(static node => node.Path).ToArray();

        // Assert
        undescribed.ShouldBeEmpty();
    }

    [Fact]
    public void Every_option_of_the_tool_has_a_description()
    {
        // Act
        var undescribed = CommandTree.Flatten(InventoryCommandLine.Create())
            .SelectMany(static node => node.Command.Options.Where(static option => string.IsNullOrWhiteSpace(option.Description)).Select(option => $"{node.Path} {option.Name}"))
            .ToArray();

        // Assert
        undescribed.ShouldBeEmpty();
    }

    [Fact]
    public void Every_argument_of_the_tool_has_a_description()
    {
        // Act
        var undescribed = CommandTree.Flatten(InventoryCommandLine.Create())
            .SelectMany(static node => node.Command.Arguments.Where(static argument => string.IsNullOrWhiteSpace(argument.Description)).Select(argument => $"{node.Path} {argument.Name}"))
            .ToArray();

        // Assert
        undescribed.ShouldBeEmpty();
    }

    [Fact]
    public void Every_site_option_is_required_wherever_it_appears()
    {
        // Act
        var optional = CommandTree.Flatten(InventoryCommandLine.Create())
            .SelectMany(static node => node.Command.Options.Where(static option => option.Name == "--site" && !option.Required).Select(_ => node.Path))
            .ToArray();

        // Assert
        optional.ShouldBeEmpty();
    }
}
