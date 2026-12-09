using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace SharedKernel.AspNetCore.Analyzers;

/// <summary>Reads service-boundary catalog files into a catalog and the rows that cannot be used.</summary>
internal sealed class ServiceBoundaryCatalogParser
{
    private const string Kinds = "name, assembly, resource, resource-constant, client-namespace, client-type";

    private readonly ServiceBoundaryCatalog _catalog = new();
    private readonly ImmutableArray<ServiceBoundaryCatalogError>.Builder _errors = ImmutableArray.CreateBuilder<ServiceBoundaryCatalogError>();
    private readonly HashSet<string> _named = new(StringComparer.Ordinal);
    private readonly List<KeyValuePair<ServiceBoundary, ServiceBoundaryCatalogError>> _constantRows = [];
    private readonly Dictionary<string, ServiceBoundary> _services = new(StringComparer.Ordinal);

    /// <summary>Gets the catalog built from the rows read so far.</summary>
    public ServiceBoundaryCatalog Catalog => _catalog;

    /// <summary>Reads one catalog file; an unreadable file is an error at its start.</summary>
    /// <param name="file">The catalog file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public void Read(AdditionalText file, CancellationToken cancellationToken)
    {
        var text = file.GetText(cancellationToken);
        if (text is null)
        {
            _errors.Add(new ServiceBoundaryCatalogError(file.Path, default, default, "the catalog could not be read."));
            return;
        }

        foreach (var line in text.Lines)
        {
            var row = line.ToString().Trim();
            if (row.Length == 0 || row[0] == '#')
            {
                continue;
            }

            var place = new ServiceBoundaryCatalogError(file.Path, line.Span, text.Lines.GetLinePositionSpan(line.Span), string.Empty);
            if (ReadRow(row, place) is { } message)
            {
                _errors.Add(new ServiceBoundaryCatalogError(place.Path, place.Span, place.LineSpan, message));
            }
        }
    }

    /// <summary>Finishes the catalog and returns every row that cannot be used.</summary>
    /// <returns>The errors, in file and row order, followed by those that need the whole catalog.</returns>
    public ImmutableArray<ServiceBoundaryCatalogError> Complete()
    {
        foreach (var row in _constantRows)
        {
            if (row.Key.PrimaryResource is null)
            {
                _errors.Add(new ServiceBoundaryCatalogError(
                    row.Value.Path,
                    row.Value.Span,
                    row.Value.LineSpan,
                    $"service '{row.Key.Id}' needs a resource row for its resource constant to stand for."));
            }
        }

        _constantRows.Clear();
        return _errors.ToImmutable();
    }

    private string? ReadRow(string row, ServiceBoundaryCatalogError place)
    {
        var cells = row.Split('|').Select(static cell => cell.Trim()).ToArray();
        if (cells.Length != 3 || cells.Any(string.IsNullOrWhiteSpace))
        {
            return "expected service | kind | value.";
        }

        if (ParseKind(cells[1]) is not { } kind)
        {
            return $"unknown kind '{cells[1]}'; expected one of {Kinds}.";
        }

        var value = cells[2];
        if (DescribeInvalidValue(kind, value) is { } invalid)
        {
            return invalid;
        }

        if (!_services.TryGetValue(cells[0], out var service))
        {
            service = new ServiceBoundary(cells[0]);
            _services.Add(cells[0], service);
        }

        if (kind == ServiceBoundaryKind.Name)
        {
            service.DisplayName = value;
            return _named.Add(service.Id) ? null : $"service '{service.Id}' already has a name.";
        }

        if (!_catalog.TryAdd(kind, value, service))
        {
            return $"{cells[1]} '{value}' is declared more than once.";
        }

        if (kind == ServiceBoundaryKind.ResourceConstant)
        {
            _constantRows.Add(new KeyValuePair<ServiceBoundary, ServiceBoundaryCatalogError>(service, place));
        }

        return null;
    }

    private static ServiceBoundaryKind? ParseKind(string kind) => kind switch
    {
        "name" => ServiceBoundaryKind.Name,
        "assembly" => ServiceBoundaryKind.Assembly,
        "resource" => ServiceBoundaryKind.Resource,
        "resource-constant" => ServiceBoundaryKind.ResourceConstant,
        "client-namespace" => ServiceBoundaryKind.ClientNamespace,
        "client-type" => ServiceBoundaryKind.ClientType,
        _ => null,
    };

    private static string? DescribeInvalidValue(ServiceBoundaryKind kind, string value)
    {
        return kind switch
        {
            ServiceBoundaryKind.Resource when Uri.CheckHostName(value) == UriHostNameType.Unknown =>
                $"resource '{value}' is not a host name.",
            ServiceBoundaryKind.ResourceConstant when !IsQualifiedName(value, minimumParts: 2) =>
                $"resource-constant '{value}' is not a fully qualified field name.",
            ServiceBoundaryKind.ClientNamespace or ServiceBoundaryKind.ClientType when !IsQualifiedName(value, minimumParts: 1) =>
                $"'{value}' is not a qualified C# name.",
            _ => null,
        };
    }

    private static bool IsQualifiedName(string value, int minimumParts)
    {
        var parts = value.Split('.');
        return parts.Length >= minimumParts && parts.All(SyntaxFacts.IsValidIdentifier);
    }
}
