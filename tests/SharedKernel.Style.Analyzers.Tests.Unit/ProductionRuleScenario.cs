namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Builds sources for the rules that check production code only: SKSTYLE036 and SKSTYLE037.</summary>
internal static class ProductionRuleScenario
{
    /// <summary>Returns a class that holds the member, beside a type whose members are named like the ones the rules look for.</summary>
    /// <param name="member">The member under test.</param>
    public static string Source(string member) => $$"""
        public sealed class Own
        {
            public int Result => 1;

            public string Message => "own";

            public void Wait() { }

            public Own GetAwaiter() => this;

            public int GetResult() => 1;
        }

        public sealed class Worker
        {
            {{member}}
        }
        """;

    /// <summary>Returns a stream whose synchronous read, which the base class requires, runs the statement.</summary>
    /// <param name="statement">The statement under test, which returns the number of bytes read.</param>
    public static string StreamSource(string statement) => $$"""
        public sealed class Forward(System.IO.Stream inner) : System.IO.Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => 0;
            public override long Position { get => 0; set { } }
            public override void Flush() { }
            public override long Seek(long offset, System.IO.SeekOrigin origin) => 0;
            public override void SetLength(long value) { }
            public override void Write(byte[] buffer, int offset, int count) { }
            public override int Read(byte[] buffer, int offset, int count)
            {
                {{statement}}
            }
        }
        """;

    /// <summary>Returns a class that holds the member beside a private constant and a constant of another class, each a message.</summary>
    /// <param name="member">The member under test.</param>
    public static string MessageSource(string member) => $$"""
        public static class Texts
        {
            public const string Gone = "The branch is gone.";
        }

        public sealed class Reader
        {
            private const string Moved = "The default branch moved.";

            {{member}}
        }
        """;
}
