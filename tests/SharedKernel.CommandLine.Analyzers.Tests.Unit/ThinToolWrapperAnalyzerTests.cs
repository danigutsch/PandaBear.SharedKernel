using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.CommandLine.Analyzers.Tests.Unit;

/// <summary>Tests that the thin tool wrapper analyzer reports direct HTTP requests (SKCLI001) and implementation types (SKCLI002) only where intended.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ThinToolWrapperCapability)]
public sealed class ThinToolWrapperAnalyzerTests
{
    [Fact]
    public void Supported_diagnostics_match_the_thin_tool_wrapper_descriptor_contract()
    {
        // Arrange
        var analyzer = new ThinToolWrapperAnalyzer();

        // Act
        var descriptors = analyzer.SupportedDiagnostics;

        // Assert
        descriptors.Select(static descriptor => descriptor.Id).ToArray()
            .ShouldBe([CommandLineDiagnosticIds.ToolHttpRequest, CommandLineDiagnosticIds.ToolImplementationType]);
        descriptors.Select(static descriptor => descriptor.HelpLinkUri).ToArray().ShouldBe(
        [
            "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.CommandLine.Analyzers/README.md#skcli001",
            "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.CommandLine.Analyzers/README.md#skcli002",
        ]);
        foreach (var descriptor in descriptors)
        {
            descriptor.DefaultSeverity.ShouldBe(DiagnosticSeverity.Warning);
            descriptor.IsEnabledByDefault.ShouldBeTrue("no rule waits for a second switch");
            descriptor.Category.ShouldBe("Design");
        }
    }

    [Theory]
    [InlineData("http.GetStringAsync(\"/items\")", "GetStringAsync")]
    [InlineData("http.GetFromJsonAsync<string>(\"/items\")", "GetFromJsonAsync")]
    [InlineData("invoker.SendAsync(new HttpRequestMessage(), default)", "SendAsync")]
    [InlineData("http.SendAsync(new HttpRequestMessage())", "SendAsync")]
    [InlineData("http.SendAsync(new HttpRequestMessage(), System.Threading.CancellationToken.None)", "SendAsync")]
    [InlineData("http.Send(new HttpRequestMessage())", "Send")]
    [InlineData("invoker.Send(new HttpRequestMessage(), default)", "Send")]
    [InlineData("http.GetAsync(\"/items\")", "GetAsync")]
    [InlineData("http.GetByteArrayAsync(\"/items\")", "GetByteArrayAsync")]
    [InlineData("http.GetStreamAsync(\"/items\")", "GetStreamAsync")]
    [InlineData("http.PostAsync(\"/items\", new StringContent(\"item\"))", "PostAsync")]
    [InlineData("http.PutAsync(\"/items\", new StringContent(\"item\"))", "PutAsync")]
    [InlineData("http.PatchAsync(\"/items\", new StringContent(\"item\"))", "PatchAsync")]
    [InlineData("http.DeleteAsync(\"/items\")", "DeleteAsync")]
    public async Task Tools_delegate_direct_HTTP_requests_to_library_clients(string request, string methodName)
    {
        // Arrange
        var source = ToolSources.Sending(request);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetLibraryDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldReportOnly(CommandLineDiagnosticIds.ToolHttpRequest);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain($"'{methodName}'", StringComparison.Ordinal);
        message.ShouldContain("client in a library", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tools_can_configure_transport_and_invoke_a_library_client()
    {
        // Arrange
        const string source = """
            namespace Orders.Tools;

            internal static class Tool
            {
                public static void Run(IOrderClient client)
                {
                    using var transport = new HttpClient();
                    transport.BaseAddress = new Uri("https://example.invalid/");
                    var settings = File.ReadAllText("tool-settings.json");
                    _ = client.SendAsync(transport, settings);
                }
            }

            internal interface IOrderClient
            {
                Task SendAsync(HttpClient transport, string settings);
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetLibraryDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task Tools_can_manage_transport_lifetime_without_sending_requests()
    {
        // Arrange
        const string source = """
            namespace Orders.Tools;

            internal static class Tool
            {
                public static void Run(HttpClient http, HttpMessageInvoker invoker)
                {
                    http.CancelPendingRequests();
                    invoker.Dispose();
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetLibraryDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Executable_tools_move_additional_implementation_types_to_a_library(bool topLevel)
    {
        // Arrange
        var source = ToolSources.Executable(topLevel, ToolSources.ImplementationType);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldReportOnly(CommandLineDiagnosticIds.ToolImplementationType);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        message.ShouldContain("'ChangeCounter'", StringComparison.Ordinal);
        message.ShouldContain("into a library", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Executable_tools_can_declare_only_their_entry_point(bool topLevel)
    {
        // Arrange
        var source = ToolSources.Executable(topLevel, string.Empty);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("internal sealed class AddCommand : Command { public AddCommand() : base(\"add\") { } }")]
    [InlineData("internal static class AddCommand { public static Command Create() => new(\"add\"); }")]
    [InlineData("internal static class AddCommand { public static int Run(ParseResult result) => result.Errors.Count; }")]
    [InlineData("internal static class AddOptions { private static readonly Option<string> Name = new(\"--name\"); }")]
    [InlineData("internal static class AddOptions { public static IReadOnlyList<Option<string>> All { get; } = []; }")]
    [InlineData("internal static class AddOptions { public static void Register(Symbol[] symbols) { } }")]
    [InlineData("internal sealed class AddAction : SynchronousCommandLineAction { public override int Invoke(ParseResult parseResult) => 0; }")]
    public async Task Executable_tools_can_declare_the_types_of_their_command_line(string declaration)
    {
        // Arrange
        var source = ToolSources.Executable(topLevel: true, declaration);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("internal static class ChangeCounter { public static string Count() => new Command(\"count\").Name; }")]
    [InlineData("internal static class ChangeCounter { public static int Count(List<string> changes) => changes.Count; }")]
    [InlineData("internal sealed record ChangeCounter(string Name);")]
    public async Task A_type_whose_declaration_names_no_command_line_type_is_an_implementation_type(string declaration)
    {
        // Arrange
        var source = ToolSources.Executable(topLevel: true, declaration);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldReportOnly(CommandLineDiagnosticIds.ToolImplementationType);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("'ChangeCounter'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_explicit_entry_point_type_can_have_any_name()
    {
        // Arrange
        const string source = """
            namespace Orders.Tools;

            internal static class OrderTool
            {
                public static int Main(string[] arguments) => arguments.Length;
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_partial_program_type_beside_top_level_statements_is_the_entry_point_type()
    {
        // Arrange
        var source = ToolSources.Executable(topLevel: true, """
            internal static partial class Program
            {
                private static int Count(string[] changes) => changes.Length;
            }
            """);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_type_nested_in_the_entry_point_type_is_an_implementation_type()
    {
        // Arrange
        var source = ToolSources.Executable(topLevel: true, """
            internal static partial class Program
            {
                private sealed class ChangeCounter;
            }
            """);

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldReportOnly(CommandLineDiagnosticIds.ToolImplementationType);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("'ChangeCounter'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_entry_point_itself_delegates_HTTP_requests()
    {
        // Arrange
        const string source = """
            using var http = new HttpClient();
            Console.WriteLine(await http.GetStringAsync("https://example.invalid/items"));
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(source);

        // Assert
        var diagnostic = diagnostics.ShouldReportOnly(CommandLineDiagnosticIds.ToolHttpRequest);
        diagnostic.GetMessage(CultureInfo.InvariantCulture).ShouldContain("'GetStringAsync'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Projects_without_an_entry_point_can_declare_types()
    {
        // Arrange
        var source = "namespace Orders.Tools;\n" + ToolSources.ImplementationType;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetLibraryDiagnostics(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    public async Task An_executable_that_the_build_packs_as_a_tool_is_checked(string packAsTool)
    {
        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(ToolSources.ThickExecutable, packAsTool);

        // Assert
        diagnostics.Select(static diagnostic => diagnostic.Id).Order(StringComparer.Ordinal).ToArray()
            .ShouldBe([CommandLineDiagnosticIds.ToolHttpRequest, CommandLineDiagnosticIds.ToolImplementationType]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("false")]
    public async Task An_executable_that_the_build_does_not_pack_as_a_tool_is_not_checked(string packAsTool)
    {
        // Act
        var diagnostics = await AnalyzerTestHarness.GetExecutableDiagnostics(ToolSources.ThickExecutable, packAsTool);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public void Initialize_requires_a_context()
    {
        // Arrange
        var analyzer = new ThinToolWrapperAnalyzer();

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(() => analyzer.Initialize(null!));

        // Assert
        exception.ParamName.ShouldBe("context");
    }
}
