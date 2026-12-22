using Microsoft.CodeAnalysis;

namespace SharedKernel.Domain.SourceGenerator.Tests.Unit;

/// <summary>Tests that the value object generator emits creation, parsing, JSON, EF Core and template code for readonly partial record structs and reports SKMDL010 to SKMDL021 for unsupported declarations.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.ValueObjectCapability)]
public sealed class ValueObjectGeneratorTests
{
    [Fact]
    public void Generates_scalar_value_object_creation_and_parsing_for_string_record_struct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Parsing = true)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourCode.ValueObject.g.cs",
            "public readonly partial record struct TourCode",
            "private readonly string? __valueObjectValue;",
            "public string Value",
            "get => __valueObjectValue ?? throw new global::System.InvalidOperationException",
            "__valueObjectValue = value;",
            "public static TourCode Create(string value)",
            "public static bool TryCreate(string value, out TourCode result)",
            "public static bool TryParse(string? text, global::System.IFormatProvider? provider, out TourCode result)",
            "static partial void ValidateValue(string value, ref bool isValid);",
            "if (isValid)");
        generation.ShouldNotGenerateIn(
            "Demo.TourCode.ValueObject.g.cs",
            "public string Value { get; }");
    }

    [Fact]
    public void Supports_partial_validation_hook_implementation()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                static partial void ValidateValue(string value, ref bool isValid)
                {
                    isValid = !string.IsNullOrWhiteSpace(value);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);
        compilation = compilation.WithOptions(compilation.Options
            .WithNullableContextOptions(NullableContextOptions.Enable)
            .WithGeneralDiagnosticOption(ReportDiagnostic.Error));

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldCompile("The authored string validation hook must compile with nullable warnings treated as errors.");
    }

    [Fact]
    public void Generates_JSON_converter_when_JSON_is_requested()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Json = true)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourCode.Json.g.cs",
            "public sealed class JsonConverter : global::System.Text.Json.Serialization.JsonConverter<TourCode>",
            "public override TourCode Read(ref global::System.Text.Json.Utf8JsonReader reader",
            "public override void Write(global::System.Text.Json.Utf8JsonWriter writer, TourCode value",
            "reader.TokenType != global::System.Text.Json.JsonTokenType.String",
            "TourCode.TryCreate(value, out var parsedValue)",
            "value.__valueObjectValue is null || !TourCode.TryCreate(value.__valueObjectValue, out _)",
            "writer.WriteStringValue(value.__valueObjectValue);",
            "throw new global::System.Text.Json.JsonException");
    }

    [Fact]
    public void Generates_JSON_converter_with_JSON_exceptions_for_invalid_scalar_values()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(global::System.Guid), Json = true, Template = ValueObjectTemplate.StronglyTypedId)]
            public readonly partial record struct TourId;

            [GenerateValueObject(UnderlyingType = typeof(int), Json = true)]
            public readonly partial record struct TourCount;

            [GenerateValueObject(UnderlyingType = typeof(decimal), Json = true)]
            public readonly partial record struct TourPrice;

            [GenerateValueObject(UnderlyingType = typeof(global::System.DateOnly), Json = true)]
            public readonly partial record struct DepartureDate;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourId.Json.g.cs",
            "reader.TokenType == global::System.Text.Json.JsonTokenType.String",
            "reader.TryGetGuid(out var value) && TourId.TryCreate(value, out var parsedValue)",
            "if (!TourId.TryCreate(value.Value, out _))");
        generation.ShouldGenerateIn(
            "Demo.TourCount.Json.g.cs",
            "reader.TokenType == global::System.Text.Json.JsonTokenType.Number",
            "reader.TryGetInt32(out var value) && TourCount.TryCreate(value, out var parsedValue)",
            "if (!TourCount.TryCreate(value.Value, out _))");
        generation.ShouldGenerateIn(
            "Demo.TourPrice.Json.g.cs",
            "reader.TokenType == global::System.Text.Json.JsonTokenType.Number",
            "reader.TryGetDecimal(out var value) && TourPrice.TryCreate(value, out var parsedValue)",
            "if (!TourPrice.TryCreate(value.Value, out _))");
        generation.ShouldGenerateIn(
            "Demo.DepartureDate.Json.g.cs",
            "reader.TokenType != global::System.Text.Json.JsonTokenType.String",
            "DepartureDate.TryCreate(parsed, out var parsedValue)",
            "if (!DepartureDate.TryCreate(value.Value, out _))");
    }

    [Fact]
    public void Generates_EF_core_converter_when_EF_core_is_requested_and_referenced()
    {
        // Arrange
        const string source = """
            namespace Microsoft.EntityFrameworkCore.Storage.ValueConversion
            {
                public sealed class ConverterMappingHints
                {
                }

                public class ValueConverter<TModel, TProvider>
                {
                    protected ValueConverter(
                        global::System.Linq.Expressions.Expression<global::System.Func<TModel, TProvider>> convertToProviderExpression,
                        global::System.Linq.Expressions.Expression<global::System.Func<TProvider, TModel>> convertFromProviderExpression,
                        ConverterMappingHints? mappingHints = null)
                    {
                    }
                }
            }

            namespace Microsoft.EntityFrameworkCore.Metadata.Builders
            {
                public class PropertyBuilder<TProperty>
                {
                    public PropertyBuilder<TProperty> HasConversion<TProvider>(
                        global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<TProperty, TProvider> converter)
                    {
                        return this;
                    }
                }
            }

            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), EfCore = true)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourCode.EfCore.g.cs",
            "public sealed class EfCoreValueConverter",
            "global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<TourCode, string>",
            "static class TourCodeEfCoreConfigurationExtensions",
            "HasValueObjectConversion(this global::Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<TourCode> propertyBuilder",
            "return propertyBuilder.HasConversion(new TourCode.EfCoreValueConverter(mappingHints));");
    }

    [Fact]
    public void Applies_assembly_defaults_to_annotated_value_objects()
    {
        // Arrange
        const string source = """
            [assembly: GenerateModelSupportDefaults(ValueObjectParsing = true, ValueObjectJson = true, ValueObjectEfCore = true)]

            namespace Microsoft.EntityFrameworkCore.Storage.ValueConversion
            {
                public sealed class ConverterMappingHints
                {
                }

                public class ValueConverter<TModel, TProvider>
                {
                    protected ValueConverter(
                        global::System.Linq.Expressions.Expression<global::System.Func<TModel, TProvider>> convertToProviderExpression,
                        global::System.Linq.Expressions.Expression<global::System.Func<TProvider, TModel>> convertFromProviderExpression,
                        ConverterMappingHints? mappingHints = null)
                    {
                    }
                }
            }

            namespace Microsoft.EntityFrameworkCore.Metadata.Builders
            {
                public class PropertyBuilder<TProperty>
                {
                    public PropertyBuilder<TProperty> HasConversion<TProvider>(
                        global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<TProperty, TProvider> converter)
                    {
                        return this;
                    }
                }
            }

            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourCode.ValueObject.g.cs",
            "public static TourCode Parse(string text");
        generation.ShouldGenerateIn(
            "Demo.TourCode.Json.g.cs",
            "public sealed class JsonConverter");
        generation.ShouldGenerateIn(
            "Demo.TourCode.EfCore.g.cs",
            "public sealed class EfCoreValueConverter");
    }

    [Fact]
    public void Value_object_attribute_options_override_assembly_defaults()
    {
        // Arrange
        const string source = """
            [assembly: GenerateModelSupportDefaults(ValueObjectParsing = true, ValueObjectJson = true)]

            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Parsing = false, Json = false)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateSingleSource();
        generation.ShouldNotGenerateIn(
            "Demo.TourCode.ValueObject.g.cs",
            "public static TourCode Parse(string text");
    }

    [Fact]
    public void Reports_diagnostic_when_EF_core_is_requested_without_reference()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), EfCore = true)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL017");
    }

    [Fact]
    public void Generates_API_version_template_route_segment_and_comparison()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(int), Parsing = true, Json = true, Template = ValueObjectTemplate.ApiVersion)]
            public readonly partial record struct ContractVersion;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.ContractVersion.ValueObject.g.cs",
            "public readonly partial record struct ContractVersion : global::System.IComparable<ContractVersion>",
            "public readonly string ToRouteSegment()",
            "return \"v\" + Value.ToString(global::System.Globalization.CultureInfo.InvariantCulture);",
            "var normalized = global::System.MemoryExtensions.AsSpan(text);",
            "global::System.MemoryExtensions.StartsWith",
            "normalized = normalized.Slice(1);",
            "var isValid = value > 0;");
        generation.ShouldNotGenerateIn(
            "Demo.ContractVersion.ValueObject.g.cs",
            "Substring(1)");
        generation.ShouldGenerateIn(
            "Demo.ContractVersion.Json.g.cs",
            "reader.TryGetInt32(out var value) && ContractVersion.TryCreate(value, out var parsedNumber)",
            "reader.TokenType != global::System.Text.Json.JsonTokenType.String",
            "throw new global::System.Text.Json.JsonException",
            "writer.WriteStringValue(value.ToRouteSegment());");
    }

    [Fact]
    public void Generates_invariant_default_for_formatted_scalar_parsing()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(int), Parsing = true)]
            public readonly partial record struct TourCount;

            [GenerateValueObject(UnderlyingType = typeof(decimal), Parsing = true)]
            public readonly partial record struct TourPrice;

            [GenerateValueObject(UnderlyingType = typeof(global::System.DateOnly), Parsing = true)]
            public readonly partial record struct DepartureDate;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourCount.ValueObject.g.cs",
            "provider ?? global::System.Globalization.CultureInfo.InvariantCulture");
        generation.ShouldGenerateIn(
            "Demo.TourPrice.ValueObject.g.cs",
            "provider ?? global::System.Globalization.CultureInfo.InvariantCulture");
        generation.ShouldGenerateIn(
            "Demo.DepartureDate.ValueObject.g.cs",
            "provider ?? global::System.Globalization.CultureInfo.InvariantCulture");
    }

    [Fact]
    public void Reports_diagnostic_when_underlying_type_is_missing()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL010");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_is_not_readonly_record_struct()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL011");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_is_not_partial()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL012");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_is_nested()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed partial class Container
            {
                [GenerateValueObject(UnderlyingType = typeof(string))]
                public readonly partial record struct TourCode;
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL013");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_is_generic()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode<T>;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL014");
    }

    [Fact]
    public void Reports_diagnostic_when_underlying_type_is_not_supported()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(global::System.DateTimeOffset))]
            public readonly partial record struct TourInstant;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL015");
    }

    [Fact]
    public void Reports_diagnostic_when_template_does_not_match_underlying_type()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.ApiVersion)]
            public readonly partial record struct TourVersion;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL018");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_declares_constructor()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                public TourCode(string value)
                {
                    Value = value;
                }

                public string Value { get; }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL019");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_declares_generated_member_name()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                public string Value => "existing";
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL020", "Value");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_declares_non_partial_validation_hook()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                private static void ValidateValue(string value, ref bool isValid)
                {
                    isValid = !string.IsNullOrWhiteSpace(value);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL020", "ValidateValue");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_declares_validation_hook_without_body()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                static partial void ValidateValue(string value, ref bool isValid);
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL020", "ValidateValue");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_declares_public_validation_hook()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                public static partial void ValidateValue(string value, ref bool isValid)
                {
                    isValid = !string.IsNullOrWhiteSpace(value);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL020", "ValidateValue");
    }

    [Fact]
    public void Reports_diagnostic_when_value_object_declares_nullable_validation_hook_value()
    {
        // Arrange
        const string source = """
            #nullable enable

            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode
            {
                static partial void ValidateValue(string? value, ref bool isValid)
                {
                    isValid = !string.IsNullOrWhiteSpace(value);
                }
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL020", "ValidateValue");
    }

    [Fact]
    public void Generates_distinct_sources_for_same_type_name_in_different_namespaces()
    {
        // Arrange
        const string source = """
            namespace First
            {
                [GenerateValueObject(UnderlyingType = typeof(string))]
                public readonly partial record struct TourCode;
            }

            namespace Second
            {
                [GenerateValueObject(UnderlyingType = typeof(string))]
                public readonly partial record struct TourCode;
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateFiles(
            "First.TourCode.ValueObject.g.cs",
            "Second.TourCode.ValueObject.g.cs");
    }

    [Fact]
    public void Generates_distinct_sources_for_underscored_type_names()
    {
        // Arrange
        const string source = """
            namespace Demo
            {
                [GenerateValueObject(UnderlyingType = typeof(string))]
                public readonly partial record struct Tour_Code;
            }

            namespace Demo.Tour
            {
                [GenerateValueObject(UnderlyingType = typeof(string))]
                public readonly partial record struct Code;
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateFiles(
            "Demo.Tour_Code.ValueObject.g.cs",
            "Demo.Tour.Code.ValueObject.g.cs");
    }

    [Fact]
    public void Generates_once_when_same_partial_type_has_duplicate_value_object_attributes()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode;

            [GenerateValueObject(UnderlyingType = typeof(string))]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateSingleSource();
    }

    [Fact]
    public void Reports_diagnostic_when_same_partial_type_has_conflicting_value_object_attributes()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Parsing = true)]
            public readonly partial record struct TourCode;

            [GenerateValueObject(UnderlyingType = typeof(string), Json = true)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL021");
    }

    [Fact]
    public void Reports_diagnostic_when_same_declaration_has_conflicting_value_object_attributes()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Parsing = true)]
            [GenerateValueObject(UnderlyingType = typeof(string), Json = true)]
            public readonly partial record struct TourCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportOnlyError("SKMDL021");
    }

    [Fact]
    public void Does_not_report_conflict_when_API_version_attributes_differ_only_by_redundant_parsing_option()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(int), Parsing = false, Template = ValueObjectTemplate.ApiVersion)]
            [GenerateValueObject(UnderlyingType = typeof(int), Parsing = true, Template = ValueObjectTemplate.ApiVersion)]
            public readonly partial record struct ContractVersion;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateSingleSource();
    }

    [Fact]
    public void Generates_template_validation_for_reusable_technical_invariants()
    {
        // Arrange
        const string source = """
            namespace Demo;

            [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.NonEmptyString)]
            public readonly partial record struct TourName;

            [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.Slug)]
            public readonly partial record struct TourSlug;

            [GenerateValueObject(UnderlyingType = typeof(global::System.Guid), Template = ValueObjectTemplate.StronglyTypedId)]
            public readonly partial record struct TourId;

            [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.IsoCode)]
            public readonly partial record struct CountryCode;
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldGenerateIn(
            "Demo.TourName.ValueObject.g.cs",
            "var isValid = !string.IsNullOrWhiteSpace(value);");
        generation.ShouldGenerateIn(
            "Demo.TourSlug.ValueObject.g.cs",
            "private static bool IsSlug(string value)");
        generation.ShouldGenerateIn(
            "Demo.TourId.ValueObject.g.cs",
            "var isValid = value != global::System.Guid.Empty;");
        generation.ShouldGenerateIn(
            "Demo.CountryCode.ValueObject.g.cs",
            "private static bool IsIsoCode(string value)");
    }

    [Fact]
    public void Generated_value_object_support_compiles()
    {
        // Arrange
        const string source = """
            namespace Microsoft.EntityFrameworkCore.Storage.ValueConversion
            {
                public sealed class ConverterMappingHints
                {
                }

                public class ValueConverter<TModel, TProvider>
                {
                    protected ValueConverter(
                        global::System.Linq.Expressions.Expression<global::System.Func<TModel, TProvider>> convertToProviderExpression,
                        global::System.Linq.Expressions.Expression<global::System.Func<TProvider, TModel>> convertFromProviderExpression,
                        ConverterMappingHints? mappingHints = null)
                    {
                    }
                }
            }

            namespace Microsoft.EntityFrameworkCore.Metadata.Builders
            {
                public class PropertyBuilder<TProperty>
                {
                    public PropertyBuilder<TProperty> HasConversion<TProvider>(
                        global::Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<TProperty, TProvider> converter)
                    {
                        return this;
                    }
                }
            }

            namespace Demo
            {
                [GenerateValueObject(UnderlyingType = typeof(string), Parsing = true)]
                public readonly partial record struct TourCode;

                [GenerateValueObject(UnderlyingType = typeof(global::System.Guid), Parsing = true)]
                public readonly partial record struct TourId;

                [GenerateValueObject(UnderlyingType = typeof(decimal), Parsing = true)]
                public readonly partial record struct Price;

                [GenerateValueObject(UnderlyingType = typeof(global::System.DateOnly), Parsing = true, Json = true)]
                public readonly partial record struct DepartureDate;

                [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.NonEmptyString)]
                public readonly partial record struct TourName;

                [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.Slug)]
                public readonly partial record struct TourSlug;

                [GenerateValueObject(UnderlyingType = typeof(global::System.Guid), Template = ValueObjectTemplate.StronglyTypedId)]
                public readonly partial record struct StrongTourId;

                [GenerateValueObject(UnderlyingType = typeof(int), Template = ValueObjectTemplate.StronglyTypedId)]
                public readonly partial record struct NumericTourId;

                [GenerateValueObject(UnderlyingType = typeof(string), Template = ValueObjectTemplate.IsoCode)]
                public readonly partial record struct CountryCode;

                [GenerateValueObject(UnderlyingType = typeof(int), Parsing = true, Json = true, EfCore = true, Template = ValueObjectTemplate.ApiVersion)]
                public readonly partial record struct ContractVersion;
            }
            """;
        var compilation = GeneratorTestHarness.CreateCompilation(source);

        // Act
        var generation = GeneratorTestHarness.RunValueObjectGenerator(compilation);

        // Assert
        generation.ShouldReportNothing();
        generation.ShouldCompile();
    }
}
