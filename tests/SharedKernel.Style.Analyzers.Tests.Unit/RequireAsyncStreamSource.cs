namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Builds the source of a stream wrapper whose array-based async overloads return the given expressions.</summary>
internal static class RequireAsyncStreamSource
{
    /// <summary>Returns a stream that wraps another stream and overrides the array-based <c>ReadAsync</c> and <c>WriteAsync</c>.</summary>
    /// <param name="read">The expression that <c>ReadAsync(byte[], int, int, CancellationToken)</c> returns.</param>
    /// <param name="write">The expression that <c>WriteAsync(byte[], int, int, CancellationToken)</c> returns.</param>
    /// <returns>The source of the wrapper.</returns>
    public static string Wrapper(string read, string write) => $$"""
        public sealed class Wrapper(Stream inner) : Stream
        {
            private readonly Stream _inner = inner;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => true;
            public override long Length => 0;
            public override long Position { get => 0; set { } }
            public override void Flush() { }
            public override int Read(byte[] buffer, int offset, int count) => 0;
            public override long Seek(long offset, SeekOrigin origin) => 0;
            public override void SetLength(long value) { }
            public override void Write(byte[] buffer, int offset, int count) { }
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                {{read}};
            public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                {{write}};
        }
        """;
}
