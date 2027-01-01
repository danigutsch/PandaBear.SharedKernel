namespace SharedKernel.CommandLine.Analyzers.Tests.Unit;

/// <summary>Source fixtures for the thin tool wrapper analyzer tests.</summary>
internal static class ToolSources
{
    /// <summary>A type that holds implementation, declared beside an entry point.</summary>
    public const string ImplementationType = """
        internal static class ChangeCounter
        {
            internal static int CountChanges(string[] changes) => changes.Length;
        }
        """;

    /// <summary>An executable that sends an HTTP request itself and declares an implementation type.</summary>
    public const string ThickExecutable = """
        using var http = new HttpClient();
        Console.WriteLine(await http.GetStringAsync("https://example.invalid/items"));

        """ + ImplementationType;

    private const string TopLevelEntryPoint = """
        Console.WriteLine(args.Length);
        """;

    private const string ExplicitEntryPoint = """
        namespace Orders.Tools;

        internal static class Program
        {
            public static void Main(string[] arguments)
            {
                var configuration = arguments.Length > 0 ? arguments[0] : string.Empty;
                Console.WriteLine(configuration);
            }
        }
        """;

    /// <summary>Returns a tool method that evaluates <paramref name="request"/> on an <c>http</c> client or an <c>invoker</c>.</summary>
    public static string Sending(string request) => $$"""
        namespace Orders.Tools;

        internal static class Tool
        {
            public static void Run(HttpClient http, HttpMessageInvoker invoker)
            {
                _ = {{request}};
            }
        }
        """;

    /// <summary>Returns an executable whose entry point is top-level statements or an explicit <c>Main</c>, followed by <paramref name="declarations"/>.</summary>
    public static string Executable(bool topLevel, string declarations) =>
        (topLevel ? TopLevelEntryPoint : ExplicitEntryPoint) + "\n" + declarations;
}
