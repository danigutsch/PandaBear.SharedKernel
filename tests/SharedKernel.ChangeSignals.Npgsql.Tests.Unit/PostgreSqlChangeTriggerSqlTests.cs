namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Pins the exact SQL text, because migrations of consumers keep it as a literal.</summary>
public sealed class PostgreSqlChangeTriggerSqlTests
{
    private const string KeyedCreate = """
        CREATE OR REPLACE FUNCTION "Runs_insert_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
        DECLARE
            payloads text[];
        BEGIN
            SELECT array_agg(payload) INTO payloads
            FROM (
                SELECT DISTINCT CASE WHEN octet_length(change_key) < 8000 THEN change_key ELSE '' END AS payload
                FROM (SELECT "RunId"::text AS change_key FROM new_rows) AS changed
                LIMIT 101
            ) AS distinct_payloads;
            IF payloads IS NULL THEN
                RETURN NULL;
            END IF;
            IF cardinality(payloads) > 100 THEN
                PERFORM pg_catalog.pg_notify('runs', '');
            ELSE
                PERFORM pg_catalog.pg_notify('runs', payload) FROM unnest(payloads) AS payload;
            END IF;
            RETURN NULL;
        END;
        $change_signal$;
        CREATE OR REPLACE TRIGGER "Runs_insert_notify" AFTER INSERT ON "Runs" REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION "Runs_insert_notify"();
        CREATE OR REPLACE FUNCTION "Runs_update_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
        DECLARE
            payloads text[];
        BEGIN
            SELECT array_agg(payload) INTO payloads
            FROM (
                SELECT DISTINCT CASE WHEN octet_length(change_key) < 8000 THEN change_key ELSE '' END AS payload
                FROM (SELECT "RunId"::text AS change_key FROM new_rows UNION ALL SELECT "RunId"::text AS change_key FROM old_rows) AS changed
                LIMIT 101
            ) AS distinct_payloads;
            IF payloads IS NULL THEN
                RETURN NULL;
            END IF;
            IF cardinality(payloads) > 100 THEN
                PERFORM pg_catalog.pg_notify('runs', '');
            ELSE
                PERFORM pg_catalog.pg_notify('runs', payload) FROM unnest(payloads) AS payload;
            END IF;
            RETURN NULL;
        END;
        $change_signal$;
        CREATE OR REPLACE TRIGGER "Runs_update_notify" AFTER UPDATE ON "Runs" REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION "Runs_update_notify"();
        CREATE OR REPLACE FUNCTION "Runs_delete_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
        DECLARE
            payloads text[];
        BEGIN
            SELECT array_agg(payload) INTO payloads
            FROM (
                SELECT DISTINCT CASE WHEN octet_length(change_key) < 8000 THEN change_key ELSE '' END AS payload
                FROM (SELECT "RunId"::text AS change_key FROM old_rows) AS changed
                LIMIT 101
            ) AS distinct_payloads;
            IF payloads IS NULL THEN
                RETURN NULL;
            END IF;
            IF cardinality(payloads) > 100 THEN
                PERFORM pg_catalog.pg_notify('runs', '');
            ELSE
                PERFORM pg_catalog.pg_notify('runs', payload) FROM unnest(payloads) AS payload;
            END IF;
            RETURN NULL;
        END;
        $change_signal$;
        CREATE OR REPLACE TRIGGER "Runs_delete_notify" AFTER DELETE ON "Runs" REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION "Runs_delete_notify"();
        """;

    private const string UnkeyedCreateInSchema = """
        CREATE OR REPLACE FUNCTION "app"."Settings_insert_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
        BEGIN
            IF EXISTS (SELECT 1 FROM new_rows) THEN
                PERFORM pg_catalog.pg_notify('settings', '');
            END IF;
            RETURN NULL;
        END;
        $change_signal$;
        CREATE OR REPLACE TRIGGER "Settings_insert_notify" AFTER INSERT ON "app"."Settings" REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION "app"."Settings_insert_notify"();
        CREATE OR REPLACE FUNCTION "app"."Settings_update_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
        BEGIN
            IF EXISTS (SELECT 1 FROM new_rows) THEN
                PERFORM pg_catalog.pg_notify('settings', '');
            END IF;
            RETURN NULL;
        END;
        $change_signal$;
        CREATE OR REPLACE TRIGGER "Settings_update_notify" AFTER UPDATE ON "app"."Settings" REFERENCING OLD TABLE AS old_rows NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION "app"."Settings_update_notify"();
        CREATE OR REPLACE FUNCTION "app"."Settings_delete_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
        BEGIN
            IF EXISTS (SELECT 1 FROM old_rows) THEN
                PERFORM pg_catalog.pg_notify('settings', '');
            END IF;
            RETURN NULL;
        END;
        $change_signal$;
        CREATE OR REPLACE TRIGGER "Settings_delete_notify" AFTER DELETE ON "app"."Settings" REFERENCING OLD TABLE AS old_rows FOR EACH STATEMENT EXECUTE FUNCTION "app"."Settings_delete_notify"();
        """;

    private const string Drop = """
        DROP TRIGGER IF EXISTS "Runs_insert_notify" ON "Runs";
        DROP TRIGGER IF EXISTS "Runs_update_notify" ON "Runs";
        DROP TRIGGER IF EXISTS "Runs_delete_notify" ON "Runs";
        DROP FUNCTION IF EXISTS "Runs_insert_notify"();
        DROP FUNCTION IF EXISTS "Runs_update_notify"();
        DROP FUNCTION IF EXISTS "Runs_delete_notify"();
        """;

    private const string DropInSchema = """
        DROP TRIGGER IF EXISTS "Settings_insert_notify" ON "app"."Settings";
        DROP TRIGGER IF EXISTS "Settings_update_notify" ON "app"."Settings";
        DROP TRIGGER IF EXISTS "Settings_delete_notify" ON "app"."Settings";
        DROP FUNCTION IF EXISTS "app"."Settings_insert_notify"();
        DROP FUNCTION IF EXISTS "app"."Settings_update_notify"();
        DROP FUNCTION IF EXISTS "app"."Settings_delete_notify"();
        """;

    [Fact]
    public void The_SQL_for_a_table_with_a_key_column_is_exactly_this_text()
    {
        // Act
        var sql = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId");

        // Assert
        sql.ShouldBe(KeyedCreate.ReplaceLineEndings("\n") + "\n");
    }

    [Fact]
    public void The_SQL_for_a_table_without_a_key_column_in_a_schema_is_exactly_this_text()
    {
        // Act
        var sql = PostgreSqlChangeTriggers.CreateSql("Settings", "settings", schema: "app");

        // Assert
        sql.ShouldBe(UnkeyedCreateInSchema.ReplaceLineEndings("\n") + "\n");
    }

    [Fact]
    public void The_SQL_that_drops_the_triggers_and_functions_is_exactly_this_text()
    {
        // Act
        var sql = PostgreSqlChangeTriggers.DropSql("Runs");
        var inSchema = PostgreSqlChangeTriggers.DropSql("Settings", "app");

        // Assert
        sql.ShouldBe(Drop.ReplaceLineEndings("\n") + "\n");
        inSchema.ShouldBe(DropInSchema.ReplaceLineEndings("\n") + "\n");
    }

    [Fact]
    public void The_distinct_key_limit_sets_the_row_limit_and_the_threshold()
    {
        // Act
        var sql = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId", maxDistinctKeys: 3);
        var largest = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId", maxDistinctKeys: int.MaxValue);

        // Assert
        sql.ShouldContain("        LIMIT 4\n", StringComparison.Ordinal);
        sql.ShouldContain("    IF cardinality(payloads) > 3 THEN\n", StringComparison.Ordinal);
        largest.ShouldContain("        LIMIT 2147483648\n", StringComparison.Ordinal);
    }

    [Fact]
    public void The_SQL_never_holds_a_carriage_return()
    {
        // Act
        var sql = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId") + PostgreSqlChangeTriggers.DropSql("Runs");

        // Assert
        sql.ShouldNotContain("\r", StringComparison.Ordinal);
    }
}
