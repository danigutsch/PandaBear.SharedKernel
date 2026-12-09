using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Cooperates with the recovery provider's daemon leases and durable PostgreSQL writer fences.</summary>
internal static class GuestRecoveryInterlock
{
    // PostgreSQL quotes the database name as data. The only dynamic table names come from a fixed regclass list.
    private const string Database = """
        standby_running() (
          observed=$("$docker" exec "$1" sh -ec 'export PGPASSWORD="$POSTGRES_PASSWORD"; exec psql -X -qwAt -v ON_ERROR_STOP=1 -U postgres -d postgres -c "SELECT system_identifier FROM pg_control_system() WHERE pg_is_in_recovery()"') || return 1
          [ "$observed" = "$2" ]
        )
        database_clear() (
          result=$("$docker" exec -i "$1" sh -ec 'export PGPASSWORD="$POSTGRES_PASSWORD"; exec psql -X -qwAt -v ON_ERROR_STOP=1 -v name="$1" -U postgres -d postgres' recovery-status "$2" <<'SQL'
        SELECT 'allowed' FROM pg_database WHERE datname = :'name' AND datallowconn;
        SELECT format('SELECT ''blocked'' FROM %s WHERE database_name = %L', relation, :'name')
          FROM (VALUES (to_regclass('service_recovery.fences')), (to_regclass('service_recovery.captures')), (to_regclass('service_recovery.installations'))) AS journals(relation)
          WHERE relation IS NOT NULL
        \gexec
        SQL
          ) || return 1
          [ "$result" = allowed ]
        )
        """;

    /// <summary>Checks an existing database without changing the guest.</summary>
    private const string Probe = Database + "\ndocker=/usr/bin/docker; database_clear \"$1\" \"$2\"";

    // FD 4 is held by the native transaction, including any running Compose child. Closing it releases every
    // daemon lease, even when SSH disconnects. The lease containers only inherit the reading end of this pipe.
    /// <summary>Holds exclusive project and cluster reservations throughout a guest-side deployment.</summary>
    internal const string Leases = Database + "\n" + """
        prepare_leases() {
          lease_dir=$(mktemp -d /dev/shm/.site-operation.XXXXXXXX)
          lease_count=0; lease_pids=
          trap cleanup EXIT
          trap 'exit 75' HUP TERM INT
          mkfifo -- "$lease_dir/input"
          exec 4<>"$lease_dir/input"
        }
        cleanup() {
          exec 4>&-
          for pid in $lease_pids; do wait "$pid" || :; done
          if [ -n "${tmp:-}" ]; then rm -f -- "$tmp"; fi
          if [ -n "${claim:-}" ]; then rm -f -- "$claim"; fi
          rm -rf -- "$lease_dir"
        }
        take_lease() {
          lease_count=$((lease_count + 1)); reply=$lease_dir/ready-$lease_count
          mkfifo -- "$reply"
          "$docker" run --rm --name "$1" --network none --read-only --interactive --entrypoint sh "$helper" -ec 'echo acquired; cat >/dev/null' <"$lease_dir/input" 4>&- >"$reply" 2>/dev/null &
          lease_pids="$lease_pids $!"
          IFS= read -r answer < "$reply" && [ "$answer" = acquired ] || return 75
        }
        cluster_id() {
          "$docker" exec "$1" sh -ec 'export PGPASSWORD="$POSTGRES_PASSWORD"; exec psql -X -qwAt -v ON_ERROR_STOP=1 -U postgres -d postgres -c "SELECT system_identifier FROM pg_control_system()"'
        }
        reserve_databases() {
          while [ "$#" -gt 0 ] && [ "$1" != --assets ]; do
            id=$1; kind=$2; data=$3; database=$4; shift 4
            case "$kind" in postgres|standby:*) ;; *) continue ;; esac
            container=$("$docker" ps -aq --filter "label=com.docker.compose.project=$project" --filter "label=com.docker.compose.service=$id") || return 1
            case "$kind" in
              standby:*)
                expected=${kind#standby:}
                take_lease "service-recovery-$expected" || return 75
                standby_storage "$data" "$expected" || return 75
                if [ -n "$container" ]; then
                  standby_running "$container" "$expected" && database_clear "$container" "$database" || return 75
                fi
                continue ;;
            esac
            if [ -z "$container" ]; then
              [ "$active" = - ] || [ ! -e "$state/layout.$id" ] || return 75
              [ ! -e "$data" ] || is_empty "$data" || return 75
              continue
            fi
            cluster=$(cluster_id "$container") || return 75
            case "$cluster" in ''|*[!0-9]*) return 75 ;; esac
            [ "${#cluster}" -le 32 ] || return 75
            take_lease "service-recovery-$cluster" || return 75
            [ "$(cluster_id "$container")" = "$cluster" ] && database_clear "$container" "$database" || return 75
          done
        }
        """;

    /// <summary>Returns the first existing database that cannot be independently established as writable.</summary>
    internal static async Task<string?> BlockedDatabase(IEnumerable<PostgresService> databases, IReadOnlyDictionary<string, string> members,
        IProcessRunner observer, CancellationToken token, IReadOnlyDictionary<string, string>? replicas = null)
    {
        foreach (var database in databases)
        {
            if (members.TryGetValue(database.Id, out var container))
            {
                if (replicas is not null && replicas.TryGetValue(database.Id, out var expected))
                {
                    var checkedReplica = await ServiceGuest.Read(observer, "/bin/sh", ["-eu", "-c",
                        Database + "\ndocker=/usr/bin/docker; standby_running \"$1\" \"$2\"", "replica-status", container, expected], token).ConfigureAwait(false);
                    if (checkedReplica.IsFailure)
                    {
                        return database.Id;
                    }
                }

                var allowed = await ServiceGuest.Read(observer, "/bin/sh", ["-eu", "-c", Probe, "recovery-status", container, database.DatabaseName], token).ConfigureAwait(false);
                if (allowed.IsFailure)
                {
                    return database.Id;
                }
            }
        }

        return null;
    }
}
