using System.Runtime.Versioning;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>
/// A <c>gpg</c> script with two keys that signs with a marker instead of a signature, so that no test needs a keyring. It
/// answers with the status lines that Git reads.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class FakeGpg
{
    /// <summary>The name with which the operator selects the key.</summary>
    public const string KeyName = "operator@example.invalid";

    /// <summary>The primary fingerprint of the operator's key.</summary>
    public const string Primary = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    /// <summary>The primary fingerprint of another key.</summary>
    public const string OtherPrimary = "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB";
    private const string Subkey = "1111111111111111111111111111111111111111";

    private readonly string _directory;

    /// <summary>Writes the program. It signs with the operator's key, which is certified.</summary>
    public FakeGpg(string directory)
    {
        _directory = directory;
        Program = Path.Join(directory, "gpg");
        FakeExecutable.WriteScript(Program,
            $"""
            cd {FakeExecutable.Quote(directory)}
            case "$*" in
                *--list-secret-keys*) cat listed ;;
                *--verify*)
                    for argument; do case "$argument" in /*) signature=$argument ;; esac; done
                    cat > /dev/null
                    primary=$(sed -n 2p "$signature")
                    echo "[GNUPG:] NEWSIG"
                    echo "[GNUPG:] GOODSIG 1111111111111111 Operator"
                    echo "[GNUPG:] VALIDSIG {Subkey} 2020-01-01 1577836800 0 4 0 22 8 00 $primary"
                    echo "[GNUPG:] $(cat trust) 0 pgp" ;;
                *)
                    cat > /dev/null
                    printf '%s\n%s\n%s\n' '-----BEGIN PGP SIGNATURE-----' "$(cat signer)" '-----END PGP SIGNATURE-----'
                    printf '\n[GNUPG:] SIG_CREATED D 22 8 00 1577836800 %s\n' {Subkey} >&2 ;;
            esac

            """);
        SignWith(Primary);
        Trust("TRUST_FULLY");
        List(Primary);
    }

    /// <summary>Gets the path of the program.</summary>
    public string Program { get; }

    /// <summary>Chooses the key that makes the next signatures.</summary>
    public void SignWith(string primary) => File.WriteAllText(Path.Join(_directory, "signer"), primary + "\n");

    /// <summary>Sets the trust that the keyring gives every signature.</summary>
    public void Trust(string status) => File.WriteAllText(Path.Join(_directory, "trust"), status + "\n");

    /// <summary>Sets the secret keys that match the name.</summary>
    public void List(params string[] primaries) => File.WriteAllText(Path.Join(_directory, "listed"), string.Concat(primaries.Select(static primary =>
        $"sec:u:255:22:{primary[^16..]}:1577836800:::u:::cC:::+::ed25519:::0:\nfpr:::::::::{primary}:\nuid:u::::1577836800::X::Operator <{KeyName}>::::::::::0:\nssb:u:255:22:{Subkey[^16..]}:1577836800::::::s:::+::ed25519::\nfpr:::::::::{Subkey}:\n")));
}
