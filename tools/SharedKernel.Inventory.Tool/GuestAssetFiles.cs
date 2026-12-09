namespace SharedKernel.Inventory.Tool;

/// <summary>Installs complete content-addressed scrape directories and verifies their membership and digests.</summary>
internal static class GuestAssetFiles
{
    /// <summary>Defines the native verification and installation used inside the existing project transaction.</summary>
    internal const string Operations = """
        asset_directory() {
          case "$1" in site-config/*) ;; *) return 1 ;; esac
          generation=${1#site-config/}
          [ "${#generation}" -eq 64 ] || return 1
          case "$generation" in *[!0-9a-f]*) return 1 ;; esac
        }
        asset_entry() {
          length=${1%%:*}; pair=${1#*:}; checksum=${pair%%:*}; name=${pair#*:}
          case "$length" in ''|*[!0-9]*) return 1 ;; esac
          [ "${#checksum}" -eq 64 ] || return 1
          case "$checksum" in *[!0-9a-f]*) return 1 ;; esac
          case "$name" in
            scrape.yml) ;;
            targets/*|blueprints/*.yaml|blueprints/*.yml) case "${name#*/}" in ''|.|..|*[!a-zA-Z0-9_.-]*) return 1 ;; esac ;;
            *) return 1 ;;
          esac
        }
        asset_tree() {
          asset_entry "$1" || return 1
          case "$name" in
            scrape.yml) subtree=targets ;;
            blueprints/*) subtree=blueprints ;;
            *) return 1 ;;
          esac
        }
        check_generation() (
          folder=$1; count=$2; shift 2
          asset_tree "$1" || return 1
          trusted_tree "$folder/$subtree" no && [ -d "$folder/$subtree" ] || return 1
          [ "$(stat -c %a -- "$folder")" = 755 ] && [ "$(stat -c %a -- "$folder/$subtree")" = 755 ] || return 1
          members=$(find "$folder" -mindepth 1 -printf x) || return 1
          [ "${#members}" -eq "$((count + 1))" ] || return 1
          while [ "$count" -gt 0 ]; do
            asset_entry "$1" || return 1
            file=$folder/$name
            regular "$file" && [ "$(stat -c %a -- "$file")" = 444 ] || return 1
            [ "$(sha256sum -- "$file")" = "$checksum  $file" ] || return 1
            shift; count=$((count - 1))
          done
        )
        install_generation() (
          dir=$1; count=$2; shift 2
          asset_directory "$dir" || exit 1
          trusted_tree "$state/site-config" yes || exit 1
          stage=$(mktemp -d "$state/site-config/.stage.XXXXXXXX") || exit 1
          trap 'rm -rf -- "$stage"' EXIT
          asset_tree "$1" || exit 1
          mkdir -m 0755 -- "$stage/$subtree" || exit 1
          receive_files() {
            remaining=$count
            while [ "$remaining" -gt 0 ]; do
              asset_entry "$1" || return 1
              file=$stage/$name
              if [ "$length" -gt 0 ]; then
                dd iflag=fullblock bs="$length" count=1 status=none > "$file" || return 1
              else
                : > "$file"
              fi
              [ "$(stat -c %s -- "$file")" = "$length" ] || return 1
              chmod 0444 -- "$file" || return 1
              shift; remaining=$((remaining - 1))
            done
          }
          receive_files "$@" || exit 1
          chmod 0755 -- "$stage" || exit 1
          check_generation "$stage" "$count" "$@" || exit 1
          dest=$state/$dir
          if [ -e "$dest" ] || [ -L "$dest" ]; then
            check_generation "$dest" "$count" "$@"
          else
            mv -T -- "$stage" "$dest"
          fi
        )
        install_assets() {
          while [ "$#" -gt 0 ]; do
            directory=$1; number=$2; shift 2
            install_generation "$directory" "$number" "$@" || return 1
            shift "$number"
          done
        }
        """;

    /// <summary>Checks an existing root-owned generation without creating any files.</summary>
    internal const string Observe = GuestServiceFiles.Files + "\n" + Operations + "\n" + """
        state=$1; dir=$2; shift 2
        asset_directory "$dir"
        trusted_tree "$state/site-config" no
        if [ ! -e "$state/$dir" ] && [ ! -L "$state/$dir" ]; then
          printf missing
        else
          check_generation "$state/$dir" "$#" "$@"
          printf verified
        fi
        """;
}
