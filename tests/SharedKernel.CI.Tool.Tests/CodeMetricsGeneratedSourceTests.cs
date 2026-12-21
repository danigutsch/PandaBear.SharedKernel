using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Specifies how the metrics command treats the output of source generators.</summary>
public sealed class CodeMetricsGeneratedSourceTests
{
    private static readonly string Framework = FormattableString.Invariant($"net{Environment.Version.Major}.0");

    [Fact]
    public async Task Measures_component_code_at_its_place_in_the_razor_file()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Sample.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk.Razor"><PropertyGroup><TargetFramework>{Framework}</TargetFramework><Nullable>enable</Nullable></PropertyGroup>
            <ItemGroup><FrameworkReference Include="Microsoft.AspNetCore.App" /></ItemGroup></Project>
            """, ct);
        Directory.CreateDirectory(Path.Combine(scope.Path, "Pages"));
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Pages", "Edit.razor"), """
            <p>@Title</p>
            <Plain />

            @code {
                private string Title => _count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                private int _count;

                public void Add(int number, bool twice)
                {
                    if (number > 0 && twice)
                    {
                        _count += number;
                    }
                }

                private Microsoft.AspNetCore.Components.RenderFragment Row(int number) => @<text>
                    @if (number > 0)
                    {
                        <Plain />
                    }
                    <p class="@Title">@number</p>
                    <p>@Title</p>
                </text>;
            }
            """, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Pages", "Edit.razor.cs"), """
            namespace Sample.Pages;

            public partial class Edit
            {
                public void Reset() => _count = 0;
            }
            """, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Pages", "Plain.razor"), "<hr />", ct);
        var restore = await CodeMetricsProcess.Run(scope.Path, "restore", "Sample.csproj");
        restore.ExitCode.ShouldBe(0, restore.Error);

        // Act
        var measured = await CodeMetricsProcess.RunTool(scope.Path, "Sample.csproj", Framework, "report.json");

        // Assert
        measured.ExitCode.ShouldBe(0, measured.Error);
        using var report = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "report.json"), ct));
        var type = report.RootElement.EnumerateArray().ShouldHaveSingleItem();
        type.GetProperty("type").GetString().ShouldBe("Sample.Pages.Edit");
        type.GetProperty("methods").GetInt32().ShouldBe(2);
        type.GetProperty("connected").GetInt32().ShouldBe(1);
        var routines = type.GetProperty("routines").EnumerateArray().ToArray();
        routines.Select(routine => routine.GetProperty("name").GetString()).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe(["Sample.Pages.Edit.Add(int, bool)", "Sample.Pages.Edit.Reset()", "Sample.Pages.Edit.Row(int)"]);
        var add = routines.ShouldHaveSingleItem(static routine => routine.GetProperty("name").GetString() == "Sample.Pages.Edit.Add(int, bool)");
        add.GetProperty("file").GetString().ShouldBe("Pages/Edit.razor");
        add.GetProperty("line").GetInt32().ShouldBe(8);
        add.GetProperty("sourceLines").GetInt32().ShouldBe(7);
        add.GetProperty("cognitiveComplexity").GetInt32().ShouldBe(1);
        add.GetProperty("contributions").EnumerateArray().ShouldHaveSingleItem().GetProperty("line").GetInt32().ShouldBe(10);
        var row = routines.ShouldHaveSingleItem(static routine => routine.GetProperty("name").GetString() == "Sample.Pages.Edit.Row(int)");
        row.GetProperty("line").GetInt32().ShouldBe(16);
        row.GetProperty("sourceLines").GetInt32().ShouldBe(8);
    }

    [Fact]
    public async Task Resolves_generated_members_without_measuring_them()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Sample.csproj"),
            $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>{Framework}</TargetFramework></PropertyGroup></Project>", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Codes.cs"), """
            public static partial class Codes
            {
                [System.Text.RegularExpressions.GeneratedRegex("[a-z]+")]
                private static partial System.Text.RegularExpressions.Regex Letters();

                public static bool Matches(string text) => Letters().IsMatch(text);
            }
            """, ct);
        var restore = await CodeMetricsProcess.Run(scope.Path, "restore", "Sample.csproj");
        restore.ExitCode.ShouldBe(0, restore.Error);

        // Act
        var measured = await CodeMetricsProcess.RunTool(scope.Path, "Sample.csproj", Framework, "report.json");

        // Assert
        measured.ExitCode.ShouldBe(0, measured.Error);
        using var report = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "report.json"), ct));
        var type = report.RootElement.EnumerateArray().ShouldHaveSingleItem();
        type.GetProperty("type").GetString().ShouldBe("Codes");
        type.GetProperty("routines").EnumerateArray().ShouldHaveSingleItem().GetProperty("name").GetString().ShouldBe("Codes.Matches(string)");
    }

    [Fact]
    public async Task Fails_when_the_measured_source_does_not_compile()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Sample.csproj"), $$"""
            <Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>{{Framework}}</TargetFramework></PropertyGroup>
            <Target Name="ChangeSourceAfterTheBuild" AfterTargets="Build">
                <WriteLinesToFile File="Counter.cs" Lines="public class Counter : Missing { }" Overwrite="true" />
            </Target></Project>
            """, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Counter.cs"), "public class Counter { }", ct);
        var restore = await CodeMetricsProcess.Run(scope.Path, "restore", "Sample.csproj");
        restore.ExitCode.ShouldBe(0, restore.Error);

        // Act
        var measured = await CodeMetricsProcess.RunTool(scope.Path, "Sample.csproj", Framework, "report.json");

        // Assert
        measured.ExitCode.ShouldBe(2);
        measured.Error.ShouldContain("CS0246", StringComparison.Ordinal);
        File.Exists(Path.Combine(scope.Path, "report.json")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("true", false)]
    [InlineData("TRUE", false)]
    [InlineData("false", true)]
    [InlineData("maybe", true)]
    public async Task The_editor_configuration_decides_whether_a_project_file_is_measured(string marked, bool isMeasured)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Sample.csproj"),
            $"<Project Sdk='Microsoft.NET.Sdk'><PropertyGroup><TargetFramework>{Framework}</TargetFramework></PropertyGroup></Project>", ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, ".editorconfig"), $"""
            root = true

            [Migrations/*.cs]
            generated_code = {marked}
            """, ct);
        Directory.CreateDirectory(Path.Combine(scope.Path, "Migrations"));
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Migrations", "Initial.cs"), """
            public static partial class Schema
            {
                public static int Up() => 1;
            }
            """, ct);
        await File.WriteAllTextAsync(Path.Combine(scope.Path, "Schema.cs"), """
            public static partial class Schema
            {
                public static int Version() => Up();
            }
            """, ct);
        var restore = await CodeMetricsProcess.Run(scope.Path, "restore", "Sample.csproj");
        restore.ExitCode.ShouldBe(0, restore.Error);

        // Act
        var measured = await CodeMetricsProcess.RunTool(scope.Path, "Sample.csproj", Framework, "report.json");

        // Assert
        measured.ExitCode.ShouldBe(0, measured.Error);
        using var report = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(scope.Path, "report.json"), ct));
        var routines = report.RootElement.EnumerateArray().ShouldHaveSingleItem().GetProperty("routines").EnumerateArray()
            .Select(static routine => routine.GetProperty("name").GetString()).Order(StringComparer.Ordinal).ToArray();
        routines.ShouldBe(isMeasured ? ["Schema.Up()", "Schema.Version()"] : ["Schema.Version()"]);
    }
}
