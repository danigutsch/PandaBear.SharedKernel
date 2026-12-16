namespace SharedKernel.EventSourcing.Npgsql;

/// <summary>
/// The DDL of the PostgreSQL event-sourcing provider. The provider never creates its tables at run time; the host runs this DDL in a migration.
/// </summary>
public static class PostgreSqlEventSourcingSchema
{
    /// <summary>
    /// Returns the DDL that creates the provider schema and tables, for the host to put into its own EF Core migration.
    /// </summary>
    /// <param name="options">The provider options whose schema qualifies every object; the default schema when <see langword="null"/>.</param>
    /// <returns>The idempotent statements that create the schema, the event tables and their constraints.</returns>
    /// <exception cref="ArgumentException">Thrown when the schema of <paramref name="options"/> is not a valid unquoted PostgreSQL identifier.</exception>
    public static string CreateSchemaSql(PostgreSqlEventSourcingOptions? options)
    {
        var schema = PostgreSqlNames.Schema(options);
        return $"""
            CREATE SCHEMA IF NOT EXISTS {schema};

            CREATE TABLE IF NOT EXISTS {schema}.event_streams (
                stream_id text PRIMARY KEY,
                stream_revision bigint NOT NULL,
                created_at_utc timestamp with time zone NOT NULL,
                updated_at_utc timestamp with time zone NOT NULL
            );

            CREATE TABLE IF NOT EXISTS {schema}.events (
                position bigint GENERATED ALWAYS AS IDENTITY UNIQUE,
                event_id uuid PRIMARY KEY,
                stream_id text NOT NULL REFERENCES {schema}.event_streams(stream_id) ON DELETE RESTRICT,
                stream_revision bigint NOT NULL,
                event_type text NOT NULL,
                payload_json jsonb NOT NULL,
                recorded_at_utc timestamp with time zone NOT NULL,
                causation_event_id uuid,
                CONSTRAINT uq_events_stream_revision UNIQUE (stream_id, stream_revision)
            );

            CREATE TABLE IF NOT EXISTS {schema}.projection_checkpoints (
                projection_name text PRIMARY KEY,
                position bigint NOT NULL,
                updated_at_utc timestamp with time zone NOT NULL
            );
            """;
    }

    /// <summary>
    /// Returns the DDL that reverses <see cref="CreateSchemaSql"/>, for the <c>Down</c> method of the migration that froze the schema.
    /// </summary>
    /// <param name="options">The provider options whose schema qualifies every object; the default schema when <see langword="null"/>.</param>
    /// <returns>The statements that drop the event tables and the schema. They fail while another object still depends on the schema.</returns>
    /// <exception cref="ArgumentException">Thrown when the schema of <paramref name="options"/> is not a valid unquoted PostgreSQL identifier.</exception>
    public static string DropSchemaSql(PostgreSqlEventSourcingOptions? options)
    {
        var schema = PostgreSqlNames.Schema(options);
        return $"""
            DROP TABLE {schema}.projection_checkpoints;
            DROP TABLE {schema}.events;
            DROP TABLE {schema}.event_streams;
            DROP SCHEMA {schema};
            """;
    }
}
