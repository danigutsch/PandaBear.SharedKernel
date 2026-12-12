namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>
/// Tests how the SKTEST010 rule decides which referenced assemblies own a namespace matched by name, and where it looks for an
/// accessible <c>ActivitySource</c> in them: generated types do not make an assembly an owner, and only the matched namespace
/// is searched.
/// </summary>
public sealed class ActivitySourceNamespaceOwnerTests
{
    private const string GeneratedNamespace = "Microsoft.AspNetCore.OpenApi.Generated";

    [Theory]
    [InlineData("OpenApi.g.cs", "file static class XmlCommentCache { }", false)]
    [InlineData("OpenApi.g.cs", "file static class XmlCommentCache { }", true)]
    [InlineData("OpenApi.g.cs", "[System.CodeDom.Compiler.GeneratedCode(\"OpenApi\", \"1.0\")] internal static class XmlCommentCache { }", false)]
    [InlineData("OpenApi.g.cs", "[System.CodeDom.Compiler.GeneratedCode(\"OpenApi\", \"1.0\")] internal static class XmlCommentCache { }", true)]
    [InlineData("OpenApi.g.cs", "[System.Runtime.CompilerServices.CompilerGenerated] internal static class XmlCommentCache { }", true)]
    [InlineData("OpenApi.g.cs", "internal static class XmlCommentCache { }", false)]
    [InlineData("Extensions.cs", "public static class OpenApiExtensions { }", false)]
    [InlineData("Extensions.cs", "public static class OpenApiExtensions { }", true)]
    public async Task An_application_source_outside_the_matched_namespace_does_not_report_a_prefix_listener(string fileName, string declaration, bool emitted)
    {
        // Arrange
        var application = ActivitySourceOwnerScenario.Application(
            ActivitySourceOwnerScenario.File(fileName, GeneratedNamespace, declaration),
            ActivitySourceOwnerScenario.InternalSource("App.Documents"));
        var compilation = ActivitySourceOwnerScenario.Consumer(ActivitySourceOwnerScenario.Reference(application, emitted));

        // Act
        var count = await ActivitySourceOwnerScenario.CountIdentityDiagnostics(compilation);

        // Assert
        count.ShouldBe(0);
    }

    [Theory]
    [InlineData("Microsoft.AspNetCore.Custom", false)]
    [InlineData("Microsoft.AspNetCore.Custom", true)]
    [InlineData("Microsoft.AspNetCore.Custom.Telemetry", true)]
    public async Task An_accessible_source_inside_the_matched_namespace_reports_a_prefix_listener(string @namespace, bool emitted)
    {
        // Arrange
        var application = ActivitySourceOwnerScenario.Application(
            ActivitySourceOwnerScenario.File("OpenApi.g.cs", GeneratedNamespace, "file static class XmlCommentCache { }"),
            ActivitySourceOwnerScenario.InternalSource(@namespace));
        var compilation = ActivitySourceOwnerScenario.Consumer(ActivitySourceOwnerScenario.Reference(application, emitted));

        // Act
        var count = await ActivitySourceOwnerScenario.CountIdentityDiagnostics(compilation);

        // Assert
        count.ShouldBe(1);
    }

    [Fact]
    public async Task Generated_types_in_the_test_assembly_do_not_make_it_the_owner_of_a_matched_namespace()
    {
        // Arrange
        var compilation = ActivitySourceOwnerScenario.WithGenerated(
            ActivitySourceOwnerScenario.Consumer(),
            ActivitySourceOwnerScenario.File("OpenApi.g.cs", GeneratedNamespace, "file static class XmlCommentCache { }"));

        // Act
        var count = await ActivitySourceOwnerScenario.CountIdentityDiagnostics(compilation);

        // Assert
        count.ShouldBe(0);
    }
}
