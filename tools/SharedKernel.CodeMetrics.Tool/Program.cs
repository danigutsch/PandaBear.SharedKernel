using SharedKernel.CodeMetrics.Tool;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

const string usage = "Usage: code-metrics PROJECT FRAMEWORK OUTPUT.json\n       code-metrics compare BASE.json HEAD.json CHANGES.json\n       code-metrics check REPORT.json TARGETS.json VIOLATIONS.json [BASELINE-VIOLATIONS.json]\n       code-metrics scan PROJECTS.txt TARGETS.json BASELINES_DIRECTORY OUTPUT_DIRECTORY";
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
            // T? is also the display spelling of a nullable reference parameter. These overloads can coexist.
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

// The composite action validates its complete set of files before its first write.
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

if (args.Length != 3)
{
    Console.Error.WriteLine(usage);
    return 2;
}

if (OutputOverlaps(args[2], args[0]))
{
    return 2;
}

var project = Path.GetFullPath(args[0]);
var start = new ProcessStartInfo("dotnet") { WorkingDirectory = Path.GetDirectoryName(project)! };
var inputPath = Path.GetTempFileName();
byte[] data;
try
{
    foreach (var argument in new[] { "msbuild", project, "-nologo", "-t:Build", "-p:Configuration=Release",
        "-p:TargetFramework=" + args[1], "-getItem:Compile,ReferencePath", "-getProperty:DefineConstants",
        "-getResultOutputFile:" + inputPath })
    {
        start.ArgumentList.Add(argument);
    }

    using var process = Process.Start(start)!;
    process.WaitForExit();
    if (process.ExitCode != 0)
    {
        return process.ExitCode;
    }

    data = File.ReadAllBytes(inputPath);
}
finally
{
    File.Delete(inputPath);
}

using var input = JsonDocument.Parse(data);
var items = input.RootElement.GetProperty("Items");
var defines = input.RootElement.GetProperty("Properties").GetProperty("DefineConstants").GetString()!;
var options = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview)
    .WithPreprocessorSymbols(defines.Split(';', StringSplitOptions.RemoveEmptyEntries));
string[] Paths(string key) => items.GetProperty(key).EnumerateArray()
    .Select(item => item.GetProperty("FullPath").GetString()!).Distinct().ToArray();
var trees = Paths("Compile").Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path)).ToArray();
var compilation = CSharpCompilation.Create("Measurement", trees,
    Paths("ReferencePath").Select(path => MetadataReference.CreateFromFile(path)));
var declarations = trees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>());
var results = new List<object>();
foreach (var group in declarations.GroupBy(node => compilation.GetSemanticModel(node.SyntaxTree).GetDeclaredSymbol(node),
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
        foreach (var routine in part.Members.OfType<BaseMethodDeclarationSyntax>())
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
            var span = routine.GetLocation().GetLineSpan();
            routines.Add(new
            {
                name = RoutineName(symbol),
                file = Path.GetRelativePath(Path.GetDirectoryName(project)!, span.Path).Replace(Path.DirectorySeparatorChar, '/'),
                line = span.StartLinePosition.Line + 1,
                sourceLines = span.EndLinePosition.Line - span.StartLinePosition.Line + 1,
                parameters = symbol.Parameters.Length,
                cognitiveComplexity = points.Sum(point => point.Cost),
                contributions = points.Select(point => new
                {
                    line = point.Location.GetLineSpan().StartLinePosition.Line + 1,
                    cost = point.Cost
                }),
                branchComplexity = 1 + decisions
            });
        }

        foreach (var node in part.DescendantNodes(n => n == part || n is not BaseTypeDeclarationSyntax).OfType<SimpleNameSyntax>())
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

        foreach (var declaration in part.Members.OfType<MethodDeclarationSyntax>())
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
        file = fileLocal ? Path.GetRelativePath(Path.GetDirectoryName(project)!, group.First().SyntaxTree.FilePath).Replace(Path.DirectorySeparatorChar, '/') : null,
        stateful = owner.GetMembers().Any(member => !member.IsStatic && member is IFieldSymbol or IPropertySymbol),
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
File.WriteAllText(args[2], JsonSerializer.Serialize(results));
return 0;
