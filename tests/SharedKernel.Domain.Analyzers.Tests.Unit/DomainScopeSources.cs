namespace SharedKernel.Domain.Analyzers.Tests.Unit;

/// <summary>Source fixtures for the domain scope tests.</summary>
internal static class DomainScopeSources
{
    private const string Contracts = """
        namespace SharedKernel.Domain
        {
            public interface IEntity<out TId>;

            public interface IAggregateRoot;

            public abstract class ValueObject;
        }

        namespace SharedKernel.Results
        {
            public class Result;

            public class Result<T>;
        }
        """;

    /// <summary>A compilation whose own types break every domain rule although none of them is a domain type.</summary>
    public const string WithoutDomainTypes = Contracts + """

        namespace Tours
        {
            public class SearchOptions
            {
                public int Limit { get; set; }

                public IList<string> Fields { get; } = new List<string>();

                public DateTime Started() => DateTime.UtcNow;

                public Guid Identify() => Guid.CreateVersion7();
            }

            public static class CsvReader
            {
                public static SharedKernel.Results.Result Read() => new();
            }
        }
        """;

    /// <summary>Returns a compilation whose <paramref name="declaration"/> is a domain type with a nested type; both break the domain rules.</summary>
    public static string DomainType(string declaration) => Contracts + $$"""

        namespace Tours
        {
            public abstract class Entity : SharedKernel.Domain.IEntity<int>;

            public {{declaration}}
            {
                public int Seats { get; set; }

                public IList<string> Services { get; } = new List<string>();

                public DateTime Started() => DateTime.UtcNow;

                public Guid Identify() => Guid.CreateVersion7();

                public class Stop
                {
                    public int Position { get; set; }
                }
            }
        }
        """;
}
