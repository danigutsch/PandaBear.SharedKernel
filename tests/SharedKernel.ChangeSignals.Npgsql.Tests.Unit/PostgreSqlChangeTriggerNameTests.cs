namespace SharedKernel.ChangeSignals.Npgsql.Tests.Unit;

/// <summary>Tests which names the trigger SQL accepts and how it names its functions and triggers.</summary>
public sealed class PostgreSqlChangeTriggerNameTests
{
    [Theory]
    [InlineData("Runs")]
    [InlineData("run-changes")]
    [InlineData("1runs")]
    [InlineData("runs changed")]
    [InlineData("r\u00fcns")]
    [InlineData("")]
    public void A_channel_that_is_not_a_lower_case_unquoted_identifier_is_refused(string channel)
    {
        // Act
        Action act = () => _ = PostgreSqlChangeTriggers.CreateSql("Runs", channel, "RunId");

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe("channel");
    }

    [Fact]
    public void A_channel_longer_than_a_postgresql_name_is_refused_and_one_of_63_bytes_is_accepted()
    {
        // Arrange
        var longest = new string('c', 63);

        // Act
        Action act = () => _ = PostgreSqlChangeTriggers.CreateSql("Runs", longest + "c");
        var sql = PostgreSqlChangeTriggers.CreateSql("Runs", longest);

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe("channel");
        sql.ShouldContain($"pg_notify('{longest}', '')", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Ru\0ns")]
    [InlineData("Runs$change_signal$")]
    public void A_table_name_that_cannot_be_written_safely_is_refused(string table)
    {
        // Act
        Action create = () => _ = PostgreSqlChangeTriggers.CreateSql(table, "runs");
        Action drop = () => _ = PostgreSqlChangeTriggers.DropSql(table);

        // Assert
        create.ShouldThrow<ArgumentException>().ParamName.ShouldBe("table");
        drop.ShouldThrow<ArgumentException>().ParamName.ShouldBe("table");
    }

    [Fact]
    public void A_table_name_longer_than_a_postgresql_name_is_refused_and_one_of_63_bytes_is_accepted()
    {
        // Arrange
        var longest = new string('T', 63);

        // Act
        Action act = () => _ = PostgreSqlChangeTriggers.CreateSql(longest + "T", "runs");
        var sql = PostgreSqlChangeTriggers.CreateSql(longest, "runs");

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe("table");
        sql.ShouldContain($"AFTER INSERT ON \"{longest}\" ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Run\0Id")]
    [InlineData("Run$change_signal$Id")]
    public void A_key_column_or_schema_that_cannot_be_written_safely_is_refused(string name)
    {
        // Act
        Action column = () => _ = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", name);
        Action schema = () => _ = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", schema: name);
        Action dropSchema = () => _ = PostgreSqlChangeTriggers.DropSql("Runs", name);

        // Assert
        column.ShouldThrow<ArgumentException>().ParamName.ShouldBe("keyColumn");
        schema.ShouldThrow<ArgumentException>().ParamName.ShouldBe("schema");
        dropSchema.ShouldThrow<ArgumentException>().ParamName.ShouldBe("schema");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_distinct_key_limit_below_one_is_refused(int limit)
    {
        // Act
        Action act = () => _ = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId", maxDistinctKeys: limit);

        // Assert
        act.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("maxDistinctKeys");
    }

    [Fact]
    public void Quotes_in_a_name_are_doubled_and_the_schema_qualifies_the_table_and_the_function()
    {
        // Act
        var sql = PostgreSqlChangeTriggers.CreateSql("Run\"s", "runs", "Run\"Id", schema: "App \"Data");

        // Assert
        sql.ShouldContain("CREATE OR REPLACE FUNCTION \"App \"\"Data\".\"Run\"\"s_insert_notify\"()", StringComparison.Ordinal);
        sql.ShouldContain("AFTER INSERT ON \"App \"\"Data\".\"Run\"\"s\" ", StringComparison.Ordinal);
        sql.ShouldContain("SELECT \"Run\"\"Id\"::text AS change_key FROM new_rows", StringComparison.Ordinal);
        sql.ShouldContain("CREATE OR REPLACE TRIGGER \"Run\"\"s_insert_notify\" AFTER INSERT", StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_of_49_bytes_is_the_longest_that_keeps_the_whole_table_name()
    {
        // Arrange
        var table = new string('t', 49);

        // Act
        var sql = PostgreSqlChangeTriggers.DropSql(table);

        // Assert
        sql.ShouldContain($"DROP FUNCTION IF EXISTS \"{table}_insert_notify\"();", StringComparison.Ordinal);
    }

    [Fact]
    public void A_longer_table_name_is_cut_and_told_apart_by_a_hash_of_the_whole_name()
    {
        // Arrange
        var first = new string('t', 50);
        var second = new string('t', 49) + "u";
        var cut = new string('t', 40);

        // Act
        var firstSql = PostgreSqlChangeTriggers.DropSql(first);
        var secondSql = PostgreSqlChangeTriggers.DropSql(second);
        var create = PostgreSqlChangeTriggers.CreateSql(first, "runs");

        // Assert
        firstSql.ShouldContain($"DROP FUNCTION IF EXISTS \"{cut}_c76b8af7_insert_notify\"();", StringComparison.Ordinal);
        firstSql.ShouldContain($"DROP TRIGGER IF EXISTS \"{cut}_c76b8af7_delete_notify\" ON \"{first}\";", StringComparison.Ordinal);
        create.ShouldContain($"CREATE OR REPLACE TRIGGER \"{cut}_c76b8af7_update_notify\" AFTER UPDATE ON \"{first}\" ", StringComparison.Ordinal);
        secondSql.ShouldNotContain("_c76b8af7_", StringComparison.Ordinal);
        secondSql.ShouldContain($"DROP FUNCTION IF EXISTS \"{cut}_", StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_name_is_cut_between_characters_and_stays_within_63_bytes()
    {
        // Arrange
        var table = new string('\u00e9', 30);

        // Act
        var sql = PostgreSqlChangeTriggers.DropSql(table);

        // Assert
        var name = sql.Split('"')[1];
        name.ShouldStartWith(new string('\u00e9', 20) + "_", StringComparison.Ordinal);
        name.ShouldEndWith("_insert_notify", StringComparison.Ordinal);
        System.Text.Encoding.UTF8.GetByteCount(name).ShouldBe(63);
    }
}
