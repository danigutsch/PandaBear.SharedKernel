namespace SharedKernel.Workstation;

/// <summary>How the managed entries of <c>.ssh/authorized_keys</c> are marked, and where displaced versions of the file stay.</summary>
/// <param name="marker">
/// The comment that starts the line before the managed entries, such as <c># Example authorized_keys v1</c>. Another value makes the entries
/// of an earlier run unmanaged, so they would stay.
/// </param>
/// <param name="recovery">The name of the owner-only directory in <c>.ssh</c> that keeps the journal and every displaced file.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class AuthorizedKeysDeclaration(string marker, string recovery)
{
    private const int MaxMarkerLength = 200;

    /// <summary>Gets the comment that starts the line before the managed entries.</summary>
    public string Marker { get; } = marker ?? throw new ArgumentNullException(nameof(marker));

    /// <summary>Gets the name of the recovery directory in <c>.ssh</c>.</summary>
    public string Recovery { get; } = recovery ?? throw new ArgumentNullException(nameof(recovery));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when Marker.Length is < 3 or > MaxMarkerLength || Marker[0] != '#' || Marker[^1] == ' ' || !Marker.All(static character => character is >= ' ' and <= '~') =>
            "marker must be a comment that starts with #, has 3 to 200 printable ASCII characters, and does not end with a space.",
        _ when !SshText.IsToken(Recovery.StartsWith('.', StringComparison.Ordinal) ? Recovery[1..] : Recovery) || Recovery.StartsWith("authorized_keys", StringComparison.OrdinalIgnoreCase) =>
            "recovery must be a directory name of its own in .ssh, made of letters, digits, ., _, and -.",
        _ => null,
    };
}
