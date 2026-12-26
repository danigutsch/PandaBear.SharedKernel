namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies the one-step swap of two names.</summary>
public sealed class AtomicExchangeTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [LinuxFact]
    public void Two_names_swap_their_files_in_one_step()
    {
        // Arrange
        var first = Path.Join(directory.Path, "first");
        var second = Path.Join(directory.Path, "second");
        File.WriteAllText(first, "1");
        File.WriteAllText(second, "2");

        // Act
        var exchanged = AtomicExchange.TryExchange(first, second);

        // Assert
        exchanged.ShouldBeTrue();
        File.ReadAllText(first).ShouldBe("2");
        File.ReadAllText(second).ShouldBe("1");
    }

    [LinuxFact]
    public void A_link_is_moved_itself_and_its_target_stays()
    {
        // Arrange
        var target = Path.Join(directory.Path, "target");
        var link = Path.Join(directory.Path, "link");
        var tree = Path.Join(directory.Path, "tree");
        File.WriteAllText(target, "kept");
        File.CreateSymbolicLink(link, target);
        Directory.CreateDirectory(tree);

        // Act
        var exchanged = AtomicExchange.TryExchange(link, tree);

        // Assert
        exchanged.ShouldBeTrue();
        new FileInfo(tree).LinkTarget.ShouldBe(target);
        link.ShouldExistAsDirectory();
        File.ReadAllText(target).ShouldBe("kept");
    }

    [LinuxFact]
    public void Exchanging_with_a_missing_file_is_an_error_not_a_fallback()
    {
        // Arrange
        var present = Path.Join(directory.Path, "present");
        File.WriteAllText(present, "1");

        // Act
        Action exchange = () => AtomicExchange.TryExchange(present, Path.Join(directory.Path, "missing"));

        // Assert
        exchange.ShouldThrow<IOException>();
        File.ReadAllText(present).ShouldBe("1");
    }

    [LinuxFact]
    public void A_directory_and_an_entry_inside_it_are_not_swapped_and_stay()
    {
        // Arrange
        var outer = Path.Join(directory.Path, "outer");
        var inner = Path.Join(outer, "inner");
        Directory.CreateDirectory(inner);

        // Act
        var exchanged = AtomicExchange.TryExchange(outer, inner);

        // Assert
        exchanged.ShouldBeFalse();
        inner.ShouldExistAsDirectory();
    }

    [Theory]
    [InlineData("")]
    [InlineData("name\0suffix")]
    public void An_invalid_name_is_refused_in_either_position(string invalid)
    {
        // Act
        var asFirst = Record.Exception(() => AtomicExchange.TryExchange(invalid, "second"));
        var asSecond = Record.Exception(() => AtomicExchange.TryExchange("first", invalid));

        // Assert
        asFirst.ShouldBeOfType<ArgumentException>().ParamName.ShouldBe("first");
        asSecond.ShouldBeOfType<ArgumentException>().ParamName.ShouldBe("second");
    }
}
