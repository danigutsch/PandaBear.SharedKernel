using SharedKernel.CodeMetrics.Tool;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const string usage = "Usage: code-metrics PROJECT FRAMEWORK OUTPUT.json [PROJECT FRAMEWORK OUTPUT.json]...\n       code-metrics compare BASE.json HEAD.json CHANGES.json\n       code-metrics check REPORT.json TARGETS.json VIOLATIONS.json [BASELINE-VIOLATIONS.json]\n       code-metrics scan PROJECTS.txt TARGETS.json BASELINES_DIRECTORY OUTPUT_DIRECTORY";
if (args is ["--help"] or ["-h"])
{
    Console.Out.WriteLine(usage);
    return 0;
}

static string RoutineName(IMethodSymbol method)
{
    var format = SymbolDisplayFormat.CSharpErrorMessageFormat;
    var parts = method.ToDisplayParts(format);
    for (int i = 1; i < parts.Length; i++)
    {
        if (parts[i].ToString() == "?" && parts[i - 1].Symbol is ITypeParameterSymbol { IsValueType: true })
        {
            // WHY: T? is also the display spelling of a nullable reference parameter. These overloads can coexist.
            return method.ToDisplayString(format.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.ExpandNullable));
        }
    }

    return parts.ToDisplayString();
}

static bool OutputOverlaps(string outputPath, params string[] inputs)
{
    var fullPath = Path.GetFullPath(outputPath);
    var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (inputs.Any(input => string.Equals(Path.GetFullPath(input), fullPath, comparison)))
    {
        Console.Error.WriteLine($"Output path '{outputPath}' resolves to an input path.");
        return true;
    }

    return false;
}

if (args is ["validate-paths", var projectInput, var baselineInput, var policyInput, var reportOutput, var changesOutput, var violationsOutput])
{
    var occupied = new List<string> { projectInput };
    if (baselineInput.Length > 0)
    {
        occupied.Add(baselineInput);
    }

    if (policyInput.Length > 0)
    {
        occupied.Add(policyInput);
    }

    foreach (var destination in new[] { reportOutput, baselineInput.Length > 0 ? changesOutput : null, policyInput.Length > 0 ? violationsOutput : null })
    {
        if (destination is null)
        {
            continue;
        }

        if (OutputOverlaps(destination, [.. occupied]))
        {
            return 2;
        }

        occupied.Add(destination);
    }

    return 0;
}

if (args is ["compare", var baseline, var current, var output])
{
    return OutputOverlaps(output, baseline, current) ? 2 : ReportComparison.Write(baseline, current, output);
}

if (args is ["check", var report, var targets, var violations])
{
    return OutputOverlaps(violations, report, targets) ? 2 : MetricTargets.Check(report, targets, violations);
}

if (args is ["check", var reportPath, var policyPath, var outputPath, var allowancePath])
{
    return OutputOverlaps(outputPath, reportPath, policyPath, allowancePath) ? 2 : MetricTargets.Check(reportPath, policyPath, outputPath, allowancePath);
}

if (args is ["scan", var projects, var scanTargets, var baselines, var scanOutput])
{
    return ProjectScan.Run(projects, scanTargets, baselines, scanOutput);
}

if (args.Length == 0 || args.Length % 3 != 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

// WHY: Loading the compiler costs more than measuring a small project, so a scan gives one process many projects.
using var builds = new BuildBatch([.. args.Chunk(3).Select(static measured => (Path.GetFullPath(measured[0]), measured[1]))]);
return args.Chunk(3).Select(measured => Measure(builds, measured[0], measured[1], measured[2])).Max();

static int Measure(BuildBatch builds, string measuredProject, string measuredFramework, string reportFile)
{
    if (OutputOverlaps(reportFile, measuredProject))
    {
        return 2;
    }

    var build = builds.For(Path.GetFullPath(measuredProject), measuredFramework);
    var buildStatus = build.Run();
    if (buildStatus != 0)
    {
        return buildStatus;
    }

    var source = new MeasuredSource(build);
    var errors = source.Errors();
    if (errors.Length > 0)
    {
        // WHY: An unresolved symbol would lower the numbers without a trace.
        Console.Error.WriteLine($"The measured source of '{measuredProject}' has {errors.Length} compiler errors:");
        foreach (var error in errors.Take(20))
        {
            Console.Error.WriteLine(error);
        }

        return 2;
    }

    var compilation = source.Compilation;
    var results = new List<object>();
    foreach (var group in source.Types().GroupBy(node => compilation.GetSemanticModel(node.SyntaxTree).GetDeclaredSymbol(node),
                 SymbolEqualityComparer.Default).OrderBy(group => group.Key!.ToDisplayString(), StringComparer.Ordinal))
    {
        var owner = (INamedTypeSymbol)group.Key!;
        var fileLocal = false;
        for (var containing = owner; containing is not null; containing = containing.ContainingType)
        {
            fileLocal |= containing.IsFileLocal;
        }

        var dependencies = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var methods = new Dictionary<IMethodSymbol, HashSet<ISymbol>>(SymbolEqualityComparer.Default);
        var calls = new Dictionary<IMethodSymbol, List<IMethodSymbol>>(SymbolEqualityComparer.Default);
        var routines = new List<object>();
        foreach (var part in group)
        {
            var model = compilation.GetSemanticModel(part.SyntaxTree);
            foreach (var routine in part.Members.OfType<BaseMethodDeclarationSyntax>().Where(source.IsWritten))
            {
                var body = (SyntaxNode?)routine.Body ?? routine.ExpressionBody;
                if (body is null || model.GetDeclaredSymbol(routine) is not IMethodSymbol symbol)
                {
                    continue;
                }

                var nodes = body.DescendantNodesAndSelf(node => node is not AnonymousFunctionExpressionSyntax
                    and not LocalFunctionStatementSyntax);
                var decisions = nodes.Count(node => node.Kind() is
                    SyntaxKind.IfStatement or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement
                    or SyntaxKind.ForEachVariableStatement or SyntaxKind.WhileStatement or SyntaxKind.DoStatement
                    or SyntaxKind.CatchClause or SyntaxKind.CatchFilterClause or SyntaxKind.ConditionalExpression
                    or SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression
                    or SyntaxKind.CaseSwitchLabel or SyntaxKind.CasePatternSwitchLabel or SyntaxKind.WhenClause
                    or SyntaxKind.AndPattern or SyntaxKind.OrPattern
                    || node is SwitchExpressionArmSyntax { Pattern: not DiscardPatternSyntax });
                var points = SharedKernel.Style.Analyzers.CognitiveComplexity.Measure(routine);
                var place = source.Place(routine);
                routines.Add(new
                {
                    name = RoutineName(symbol),
                    file = place.File,
                    line = place.Line,
                    sourceLines = place.EndLine - place.Line + 1,
                    parameters = symbol.Parameters.Length,
                    cognitiveComplexity = points.Sum(point => point.Cost),
                    contributions = points.Select(point => new
                    {
                        line = source.Line(point.Location),
                        cost = point.Cost
                    }),
                    branchComplexity = 1 + decisions
                });
            }

            foreach (var node in source.Names(part))
            {
                var symbol = model.GetSymbolInfo(node).Symbol;
                var target = symbol switch
                {
                    INamedTypeSymbol named => named.OriginalDefinition,
                    IMethodSymbol or IPropertySymbol or IFieldSymbol or IEventSymbol => symbol.ContainingType?.OriginalDefinition,
                    _ => null
                };
                if (target is not null && !SymbolEqualityComparer.Default.Equals(target, owner))
                {
                    dependencies.Add(target);
                }
            }

            foreach (var declaration in part.Members.OfType<MethodDeclarationSyntax>().Where(source.IsWritten))
            {
                if (model.GetDeclaredSymbol(declaration) is not IMethodSymbol method || method.IsStatic || method.IsPartialDefinition)
                {
                    continue;
                }
                var logicalMethod = method.PartialDefinitionPart ?? method;
                var state = methods[logicalMethod] = new(SymbolEqualityComparer.Default);
                var invoked = calls[logicalMethod] = [];
                var pending = new Queue<SyntaxNode>();
                var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
                pending.Enqueue(declaration);
                while (pending.TryDequeue(out var scope))
                {
                    var references = scope.DescendantNodes(node => node == scope || node is not
                        (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax));
                    foreach (var node in references)
                    {
                        if (node is InvocationExpressionSyntax invocation
                            && model.GetSymbolInfo(invocation).Symbol is IMethodSymbol called)
                        {
                            if (called.MethodKind == MethodKind.LocalFunction && visited.Add(called.OriginalDefinition)
                                && called.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is LocalFunctionStatementSyntax local)
                            {
                                pending.Enqueue(local);
                            }
                            else if (!called.IsStatic && SymbolEqualityComparer.Default.Equals(called.ContainingType, owner))
                            {
                                invoked.Add((called.PartialDefinitionPart ?? called).OriginalDefinition);
                            }
                        }
                        else if (node is SimpleNameSyntax name && model.GetSymbolInfo(name).Symbol is { IsStatic: false } member
                            && member is IFieldSymbol or IPropertySymbol
                            && SymbolEqualityComparer.Default.Equals(member.ContainingType, owner))
                        {
                            state.Add(member.OriginalDefinition);
                        }
                    }
                }
            }
        }

        bool changed;
        do
        {
            changed = false;
            foreach (var (method, helpers) in calls)
            {
                foreach (var helper in helpers)
                {
                    if (methods.TryGetValue(helper, out var fields))
                    {
                        int before = methods[method].Count;
                        methods[method].UnionWith(fields);
                        changed |= before != methods[method].Count;
                    }
                }
            }
        } while (changed);

        var visible = methods.Where(entry => entry.Key.DeclaredAccessibility != Accessibility.Private
            || entry.Key.ExplicitInterfaceImplementations.Length > 0).Select(entry => entry.Value).ToArray();
        long pairs = (long)visible.Length * (visible.Length - 1) / 2;
        long connected = 0;
        for (int i = 0; i < visible.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (visible[i].Overlaps(visible[j]))
                {
                    connected++;
                }
            }
        }

        var inheritanceDepth = 0;
        for (var ancestor = owner.BaseType; ancestor is not null; ancestor = ancestor.BaseType)
        {
            inheritanceDepth++;
        }

        results.Add(new
        {
            type = owner.ToDisplayString(),
            fileLocal,
            file = fileLocal ? source.Place(group.First()).File : null,
            stateful = owner.GetMembers().OfType<IFieldSymbol>().Any(field => !field.IsStatic),
            inheritanceDepth,
            directInterfaces = owner.Interfaces.Length,
            routines,
            coupling = dependencies.Count,
            sharedState = methods.OrderBy(entry => entry.Key.ToDisplayString(), StringComparer.Ordinal)
                .Select(entry => new
                {
                    method = RoutineName(entry.Key),
                    members = entry.Value.Select(member => member.Name).Order(StringComparer.Ordinal)
                }),
            methods = visible.Length,
            pairs,
            connected,
            cohesion = pairs == 0 ? (double?)null : (double)connected / pairs
        });
    }
    File.WriteAllText(reportFile, JsonSerializer.Serialize(results));
    return 0;
}
