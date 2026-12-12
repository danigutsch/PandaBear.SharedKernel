extern alias styleanalyzers;

using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE026 code fixes, which restore a disabled warning after its code or move it to a SuppressMessage attribute.</summary>
public sealed class UnrestoredPragmaCodeFixTests
{
    private const string DiagnosticId = "SKSTYLE026";
    private const string RestoreTitle = "Add '#pragma warning restore";
    private const string SuppressTitle = "Replace the pragma with [SuppressMessage] on the member";

    [Fact]
    public async Task Restore_follows_the_statement_after_the_directive()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            public sealed class Plugin
            {
                public int Run()
                {
                    var first = 1;
                    #pragma warning disable CA1822 // The value is read through reflection by the host.
                    var second = first + 1;
                    return second;
                }
            }
            """);

        // Act
        var changed = await UnrestoredPragmaScenario.Apply(workspace, RestoreTitle);

        // Assert
        changed.ShouldContain("""
                    #pragma warning disable CA1822 // The value is read through reflection by the host.
                    var second = first + 1;
                    #pragma warning restore CA1822
                    return second;
            """, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_follows_the_whole_member_after_the_directive()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            public sealed class Plugin
            {
            #pragma warning disable CA1822, CA1031 // The plug-in contract needs instance members.
                public int Value()
                {
                    return 1;
                }

                public int Other() => 2;
            }
            """);

        // Act
        var changed = await UnrestoredPragmaScenario.Apply(workspace, RestoreTitle);

        // Assert
        changed.ShouldContain("""
                    return 1;
                }
            #pragma warning restore CA1822, CA1031

                public int Other() => 2;
            """, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restore_names_only_the_codes_that_stay_disabled_and_restores_all_for_a_bare_disable()
    {
        // Arrange
        var partial = CodeFixWorkspace.Create("""
            public sealed class Plugin
            {
                #pragma warning disable CA1822, CA1031 // Reasons for both.
                public int Value() => 1;
                #pragma warning restore CA1031
            }
            """);
        var bare = CodeFixWorkspace.Create("""
            public sealed class Plugin
            {
                #pragma warning disable // Reasons for all.
                public int Value() => 1;
            }
            """);

        // Act
        var partialText = await UnrestoredPragmaScenario.Apply(partial, RestoreTitle);
        var bareText = await UnrestoredPragmaScenario.Apply(bare, RestoreTitle);

        // Assert
        partialText.ShouldContain("public int Value() => 1;\n    #pragma warning restore CA1822\n", StringComparison.Ordinal);
        bareText.ShouldContain("public int Value() => 1;\n    #pragma warning restore\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_fix_is_offered_when_no_statement_or_member_follows_the_directive()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            public sealed class Plugin
            {
                public int Value() => 1;
                #pragma warning disable CA1822 // Nothing follows.
            }
            """);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        var diagnostic = diagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);

        // Assert
        actions.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_justified_analyzer_pragma_becomes_a_suppression_on_its_member()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            public sealed class Plugin
            {
                /// <summary>Loads the value.</summary>
                public Task<int> Load()
                {
                    #pragma warning disable SKSTYLE014 // The audit stamp records the "wall clock" of the host.
                    return Task.FromResult(1);
                }
            }
            """);
        UnrestoredPragmaScenario.AddAnalyzer(workspace);

        // Act
        var changed = await UnrestoredPragmaScenario.Apply(workspace, SuppressTitle);

        // Assert
        changed.ShouldContain("""
                /// <summary>Loads the value.</summary>
                [System.Diagnostics.CodeAnalysis.SuppressMessage("Style", "SKSTYLE014", Justification = "The audit stamp records the \"wall clock\" of the host.")]
                public Task<int> Load()
                {
                    return Task.FromResult(1);
            """, StringComparison.Ordinal);
        changed.ShouldNotContain("#pragma", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_short_attribute_name_is_used_when_its_namespace_is_imported()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("""
            using System.Diagnostics.CodeAnalysis;

            public sealed class Plugin
            {
            #pragma warning disable SKSTYLE001, SKSTYLE002 // The names are fixed by the plug-in host.
                public Task LoadAsync(CancellationToken token) => Task.CompletedTask;
            }
            """);
        UnrestoredPragmaScenario.AddAnalyzer(workspace);

        // Act
        var changed = await UnrestoredPragmaScenario.Apply(workspace, SuppressTitle);

        // Assert
        changed.ShouldContain("""
                [SuppressMessage("Style", "SKSTYLE001", Justification = "The names are fixed by the plug-in host.")]
                [SuppressMessage("Style", "SKSTYLE002", Justification = "The names are fixed by the plug-in host.")]
                public Task LoadAsync(CancellationToken token) => Task.CompletedTask;
            """, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("#pragma warning disable SKSTYLE021", "an unjustified pragma")]
    [InlineData("#pragma warning disable SKSTYLE021 // TODO", "a placeholder justification")]
    [InlineData("#pragma warning disable CS0618 // The obsolete overload is the subject.", "a compiler warning")]
    [InlineData("#pragma warning disable CA9999 // No loaded analyzer declares this rule.", "an unknown category")]
    [InlineData("#pragma warning disable // Everything.", "a bare disable")]
    public async Task No_suppression_is_offered_for_unsupported_pragmas(string directive, string reason)
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create($$"""
            public sealed class Plugin
            {
                public Task<int> Load()
                {
                    {{directive}}
                    return Task.FromResult(1);
                }
            }
            """);
        UnrestoredPragmaScenario.AddAnalyzer(workspace);
        var diagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        var diagnostic = diagnostics.ShouldHaveSingleItem(static item => item.Id == DiagnosticId);

        // Act
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);

        // Assert
        actions.ShouldNotContain(static action => action.Title == SuppressTitle, reason);
        actions.ShouldHaveSingleItem().Title.ShouldStartWith(RestoreTitle, StringComparison.Ordinal);
    }
}
