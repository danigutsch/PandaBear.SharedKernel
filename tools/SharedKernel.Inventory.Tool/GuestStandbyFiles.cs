namespace SharedKernel.Inventory.Tool;

/// <summary>Checks an already seeded PostgreSQL data directory before the managed project can claim it.</summary>
internal static class GuestStandbyFiles
{
    // PostgreSQL stores the unsigned system identifier first in its host-native control file.
    // The pinned database entrypoint repeats this check with pg_controldata before launching PostgreSQL.
    /// <summary>Requires the pinned major, cluster identifier and native standby signal through physical paths.</summary>
    internal const string Inspect = """
        standby_storage() (
          storage=$1; expected=$2; base=$storage/18/docker
          for directory in "$storage" "$storage/18" "$base" "$base/global"; do
            [ ! -L "$directory" ] && [ -d "$directory" ] || return 1
          done
          for file in "$base/PG_VERSION" "$base/standby.signal" "$base/global/pg_control"; do
            [ ! -L "$file" ] && [ -f "$file" ] || return 1
          done
          for entry in "$storage" "$storage/18" "$base" "$base/global" "$base/PG_VERSION" "$base/standby.signal" "$base/global/pg_control"; do
            case "$(stat -c %u -- "$entry")" in 0|999) ;; *) return 1 ;; esac
            permissions=$(stat -c %a -- "$entry")
            [ "$((0$permissions & 022))" = 0 ] || return 1
          done
          [ "$(cat -- "$base/PG_VERSION")" = 18 ] || return 1
          identifier=$(od -An -N8 -tu8 -- "$base/global/pg_control") || return 1
          set -- $identifier
          [ "$#" = 1 ] && [ "$1" = "$expected" ]
        )
        """;
}
