namespace SharedKernel.Inventory.Tool;

/// <summary>Fixed guest-side checks for the local archive state and its independently provisioned document library.</summary>
internal static class GuestPaperlessFiles
{
    /// <summary>Defines read-only checks that run both before planning and under the deployment lock.</summary>
    internal const string Inspect = """
        paperless_library() (
          library=$1; expected=$2
          trusted_tree "$library" no && [ -d "$library" ] || return 1
          marker=$library/.paperless-library
          regular "$marker" && [ "$(sha256sum -- "$marker")" = "$expected  $marker" ] || return 1
          for name in media consume export; do
            path=$library/$name
            [ ! -L "$path" ] && [ -d "$path" ] || return 1
            /usr/bin/setpriv --reuid=1000 --regid=1000 --clear-groups /bin/sh -ec '[ -r "$1" ] && [ -w "$1" ] && [ -x "$1" ]' archive-access "$path" || return 1
          done
        )
        paperless_database_id() (
          pg=$1
          for signal in standby.signal recovery.signal; do
            [ ! -e "$pg/$signal" ] && [ ! -L "$pg/$signal" ] || return 1
          done
          for directory in "$pg" "$pg/global"; do
            [ ! -L "$directory" ] && [ -d "$directory" ] || return 1
          done
          for file in "$pg/PG_VERSION" "$pg/global/pg_control"; do
            [ ! -L "$file" ] && [ -f "$file" ] || return 1
          done
          [ "$(cat -- "$pg/PG_VERSION")" = 17 ] || return 1
          [ "$(stat -c %s -- "$pg/global/pg_control")" = 8192 ] || return 1
          identifier=$(od -An -N8 -tu8 -- "$pg/global/pg_control") || return 1
          set -- $identifier
          [ "$#" = 1 ] && [ "$1" != 0 ] || return 1
          printf '%s' "$1"
        )
        paperless_local() (
          root=$1
          trusted_tree "$root" no || return 1
          retained=$(read_marker "$state/paperless-db.$id") || return 1
          if [ "$retained" != - ]; then
            [ "$(paperless_database_id "$root/postgres")" = "$retained" ] || return 1
          fi
          for name in data postgres redis; do
            path=$root/$name
            [ ! -L "$path" ] || return 1
            if [ ! -e "$path" ]; then
              [ "$active" = - ] && [ "$retained" = - ] || return 1
              continue
            fi
            uid=999; [ "$name" != data ] || uid=1000
            [ -d "$path" ] && [ "$(stat -c '%u:%g' -- "$path")" = "$uid:$uid" ] || return 1
            mode=$(stat -c %a -- "$path") && [ "$((0$mode & 0700))" = 448 ] && [ "$((0$mode & 022))" = 0 ] || return 1
          done
        )
        """;

    /// <summary>Creates missing application-owned children only inside a newly claimed local root.</summary>
    internal const string Prepare = """
        paperless_prepare() (
          for name in data postgres redis; do
            path=$1/$name
            if [ ! -d "$path" ]; then
              uid=999; [ "$name" != data ] || uid=1000
              install -d -m 0700 -o "$uid" -g "$uid" -- "$path" || return 1
            fi
          done
        )
        """;
}
