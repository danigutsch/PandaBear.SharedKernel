namespace SharedKernel.Inventory.Tool;

/// <summary>Fixed guest-side I/O primitives for claims, safe directory traversal and one locked native Compose transaction.</summary>
internal static class GuestServiceFiles
{
    /// <summary>Defines the root ownership, safe directory traversal and Compose project checks shared by guest transactions.</summary>
    internal const string Files = GuestStandbyFiles.Inspect + "\n" + GuestPaperlessFiles.Inspect + "\n" + """
        set -efu
        umask 077
        trusted_tree() (
          target=$1; create=$2; current=
          IFS=/; set -- $target; unset IFS
          for part do
            [ -n "$part" ] || continue
            current=$current/$part
            [ ! -L "$current" ] || return 1
            if [ ! -e "$current" ]; then
              [ "$create" = yes ] || return 0
              mkdir -m 0755 -- "$current" || [ -d "$current" ] || return 1
            fi
            [ -d "$current" ] && [ "$(stat -c %u -- "$current")" = 0 ] || return 1
            mode=$(stat -c %a -- "$current")
            [ "$((0$mode & 022))" = 0 ] || return 1
          done
        )
        regular() (
          [ ! -L "$1" ] && [ -f "$1" ] && [ "$(stat -c %u -- "$1")" = 0 ] || return 1
          mode=$(stat -c %a -- "$1") || return 1
          [ "$((0$mode & 022))" = 0 ]
        )
        read_marker() {
          if [ -e "$1" ] || [ -L "$1" ]; then
            regular "$1" || return 1
            cat -- "$1"
          else
            printf '%s' -
          fi
        }
        is_empty() {
          listing=$(find "$1" -mindepth 1 -maxdepth 1 -printf x -quit) && [ -z "$listing" ]
        }
        check_state() {
          trusted_tree "$state" no || return 1
          owner=$(read_marker "$state/owner") || return 1
          active=$(read_marker "$state/active") || return 1
          previous=$(read_marker "$state/credentials") || return 1
          pending=$(read_marker "$state/pending") || return 1
          verified=$(read_marker "$state/verified") || return 1
          if [ "$owner" = - ]; then
            [ ! -d "$state" ] || is_empty "$state" || return 1
            [ "$active" = - ] && [ "$previous" = - ] && [ "$pending" = - ] && [ "$verified" = - ] || return 1
          else
            [ "$owner" = "$host/$project" ] || return 1
          fi
          if [ "$active" != - ]; then
            [ "${#active}" = 64 ] && [ "$previous" != - ] || return 1
            case "$active" in *[!0-9a-f]*) return 1 ;; esac
            accepted=$state/compose-$active.yaml
            regular "$accepted" || return 1
            [ "$(sha256sum -- "$accepted")" = "$active  $accepted" ] || return 1
          fi
        }
        check_layout() (
          id=$1; kind=$2; data=$3
          trusted_tree "${data%/*}" no || return 1
          [ ! -L "$data" ] && { [ ! -e "$data" ] || [ -d "$data" ]; } || return 1
          layout=$(read_marker "$state/layout.$id") || return 1
          case "$kind" in
            paperless-library:*)
              paperless_library "$data" "${kind#paperless-library:}" || return 1
              [ "$layout" = - ] || [ "$layout" = "$kind:$data" ] || return 1
              return 0 ;;
            standby:*)
              standby_storage "$data" "${kind#standby:}" || return 1
              [ "$layout" = - ] || [ "$layout" = "$kind:$data" ] || return 1
              return 0 ;;
          esac
          if [ "$kind" = syncthing ] && [ -d "$data" ]; then
            [ "$(stat -c '%u:%g' -- "$data")" = '1000:1000' ] || return 1
            mode=$(stat -c %a -- "$data") || return 1
            [ "$((0$mode & 0700))" -eq "$((0700))" ] || return 1
          fi
          if [ "$layout" = - ]; then
            if [ -e "$data" ]; then
              if [ "$kind" != syncthing ]; then trusted_tree "$data" no || return 1; fi
              is_empty "$data" || return 1
            fi
          else
            [ "$layout" = "$kind:$data" ] && [ -d "$data" ] || return 1
            case "$kind" in
              paperless) paperless_local "$data" || return 1 ;;
              forgejo|authentik)
                trusted_tree "$data" no || return 1
                children="data config"
                [ "$kind" != authentik ] || children="data templates certs"
                for child in $children; do
                  path=$data/$child
                  [ ! -L "$path" ] || return 1
                  [ -e "$path" ] || continue
                  [ -d "$path" ] || return 1
                  if [ "$child" = certs ]; then
                    trusted_tree "$path" no || return 1
                  else
                    [ "$(stat -c '%u:%g' -- "$path")" = '1000:1000' ] || return 1
                    if [ "$kind" = authentik ]; then
                      mode=$(stat -c %a -- "$path")
                      [ "$((0$mode & 0700))" = 448 ] && [ "$((0$mode & 022))" = 0 ] || return 1
                    fi
                  fi
                done ;;
            esac
          fi
        )
        validate_layouts() { while [ "$#" -gt 0 ] && [ "$1" != --assets ]; do check_layout "$1" "$2" "$3" || return 1; shift 4; done; }
        write_marker() (
          temporary=$(mktemp "$state/.marker.XXXXXXXXXX")
          trap 'rm -f -- "$temporary"' EXIT
          printf '%s' "$2" > "$temporary"
          mv -Tf -- "$temporary" "$1"
        )
        check_project() (
          ids=$(/usr/bin/docker ps -aq --filter "label=com.docker.compose.project=$project") || return 1
          for container in $ids; do
            [ "$owner" != - ] || return 1
            working=$(/usr/bin/docker inspect --format '{{index .Config.Labels "com.docker.compose.project.working_dir"}}' "$container") || return 1
            [ "$working" = "$state" ] || return 1
            if [ "${roster+x}" = x ]; then
              service=$(/usr/bin/docker inspect --format '{{index .Config.Labels "com.docker.compose.service"}}' "$container") || return 1
              case " $roster " in *" $service "*) ;; *) return 1 ;; esac
            fi
          done
        )
        """;

    /// <summary>Checks existing ownership and returns the last artifact digest and encrypted credential provenance.</summary>
    internal const string Observe = Files + "\n" + """
        state=$1; host=$2; project=$3; shift 3
        check_state
        check_project
        while [ "$#" -gt 0 ]; do check_layout "$1" "$2" "$3"; shift 4; done
        printf '%s\n%s\n%s\n%s\n' "$active" "$previous" "$pending" "$verified"
        """;

    /// <summary>Opens the root-owned state directory and holds its kernel lock for the entire transaction.</summary>
    internal const string Lock = Files + "\n" + """
        state=$1; host=$2; project=$3; transaction=$4; shift 4
        check_state
        check_project
        trusted_tree "$state" yes
        trusted_tree /run/site-deployment-locks yes
        exec /usr/bin/flock -n "/run/site-deployment-locks/$project" /usr/bin/flock -n "$state" /bin/sh -eu -c "$transaction" service-deploy "$state" "$host" "$project" "$@"
        """;

    /// <summary>Revalidates the observed claims under lock, persists ownership and consumes a framed artifact and dotenv stream.</summary>
    internal const string Apply = Files + "\n" + GuestRecoveryInterlock.Leases + "\n" + GuestAssetFiles.Operations + "\n" + GuestPaperlessFiles.Prepare + "\n" + """
        state=$1; host=$2; project=$3; observed=$4; observed_credentials=$5; digest=$6; credentials=$7; length=$8; forced=$9; shift 9; roster=$1; helper=$2; observed_pending=$3; attempt=$4; shift 4
        check_state
        if [ "$active" != "$observed" ] || [ "$previous" != "$observed_credentials" ] || [ "$pending" != "$observed_pending" ]; then exit 75; fi
        check_project
        validate_layouts "$@"
        [ "$(stat -f -c %T /dev/shm)" = tmpfs ]
        docker=/usr/bin/docker
        prepare_leases
        if [ "$helper" != - ]; then
          take_lease "site-operation-$project"
          reserve_databases "$@"
        fi
        if [ "$owner" = - ]; then
          claim=$(mktemp "${state%/*}/.compose-owner.XXXXXXXXXX")
          printf '%s' "$host/$project" > "$claim"
          ln -- "$claim" "$state/owner"
          rm -- "$claim"
        fi
        tmp=$(mktemp "$state/.compose.XXXXXXXXXX")
        dd iflag=fullblock bs="$length" count=1 status=none > "$tmp"
        test "$(sha256sum -- "$tmp")" = "$digest  $tmp"
        artifact=$state/compose-$digest.yaml
        if [ -e "$artifact" ] || [ -L "$artifact" ]; then
          regular "$artifact" || exit 1
          cmp -s -- "$tmp" "$artifact"
        else
          ln -- "$tmp" "$artifact"
        fi
        while [ "$#" -gt 0 ] && [ "$1" != --assets ]; do
          id=$1; kind=$2; data=$3; shift 4
          case "$kind" in
            paperless-library:*)
              paperless_library "$data" "${kind#paperless-library:}"
              if [ ! -e "$state/layout.$id" ]; then write_marker "$state/layout.$id" "$kind:$data"; fi
              continue ;;
          esac
          trusted_tree "${data%/*}" yes
          if [ ! -d "$data" ]; then
            if [ "$kind" = syncthing ]; then
              install -d -m 0750 -o 1000 -g 1000 -- "$data"
            else
              mkdir -m 0755 -- "$data"
            fi
          fi
          if [ ! -e "$state/layout.$id" ]; then write_marker "$state/layout.$id" "$kind:$data"; fi
          case "$kind" in
            paperless) paperless_prepare "$data" ;;
            forgejo|authentik)
              children="data config"
              if [ "$kind" = authentik ]; then
                children="data templates"
                if [ ! -d "$data/certs" ]; then install -d -m 0755 -- "$data/certs"; fi
              fi
              for child in $children; do
                if [ ! -d "$data/$child" ]; then install -d -m 0750 -o 1000 -g 1000 -- "$data/$child"; fi
              done ;;
          esac
        done
        if [ "$#" -gt 0 ]; then shift; install_assets "$@"; fi
        write_marker "$state/pending" "$attempt"
        private=$(mktemp /dev/shm/compose.XXXXXXXXXX)
        exec 3<>"$private"
        rm -- "$private"
        cat >&3
        compose() { /usr/bin/env -i PATH=/usr/bin:/bin HOME=/root /usr/bin/docker compose --project-name "$project" --project-directory "$state" --file "$artifact" --env-file "/proc/$$/fd/3" "$@" >/dev/null 2>&1; }
        if [ -n "$forced" ]; then compose up --detach --no-build --force-recreate --no-deps $forced; fi
        compose up --detach --no-build --wait --wait-timeout 240
        """;

    /// <summary>Commits the independently verified attempt under the project and database reservations.</summary>
    internal const string Accept = Files + "\n" + GuestRecoveryInterlock.Leases + "\n" + """
        state=$1; host=$2; project=$3; attempt=$4; digest=$5; credentials=$6; roster=$7; helper=$8; shift 8
        check_state
        [ "$owner" = "$host/$project" ] && [ "$pending" = "$attempt" ] || exit 75
        check_project
        validate_layouts "$@"
        artifact=$state/compose-$digest.yaml
        regular "$artifact" && [ "$(sha256sum -- "$artifact")" = "$digest  $artifact" ] || exit 75
        docker=/usr/bin/docker
        prepare_leases
        if [ "$helper" != - ]; then
          take_lease "site-operation-$project"
          reserve_databases "$@"
        fi
        while [ "$#" -gt 0 ]; do
          if [ "$2" = paperless ]; then
            cluster=$(paperless_database_id "$3/postgres")
            write_marker "$state/paperless-db.$1" "$cluster"
          fi
          shift 4
        done
        write_marker "$state/credentials" "$credentials"
        write_marker "$state/active" "$digest"
        write_marker "$state/verified" "$digest:$credentials"
        rm -- "$state/pending"
        """;
}
