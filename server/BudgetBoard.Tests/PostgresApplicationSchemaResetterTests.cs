using BudgetBoard.WebAPI.Services;
using FluentAssertions;
using Npgsql;
using NpgsqlTypes;

namespace BudgetBoard.IntegrationTests;

public class PostgresApplicationSchemaResetterTests
{
    [SuperuserServiceTests.PostgreSqlFact]
    public async Task ResetAsync_DropsApplicationSchemaObjectsAndClearsLargeObjects()
    {
        var connectionString = Environment.GetEnvironmentVariable(
            "BUDGET_BOARD_TEST_POSTGRES_CONNECTION_STRING"
        )!;
        var applicationSchema = $"restore_app_{Guid.NewGuid():N}";
        var unrelatedSchema = $"restore_unrelated_{Guid.NewGuid():N}";
        uint? largeObjectId = null;
        using var commandBuilder = new NpgsqlCommandBuilder();
        var applicationSchemaIdentifier = commandBuilder.QuoteIdentifier(applicationSchema);
        var unrelatedSchemaIdentifier = commandBuilder.QuoteIdentifier(unrelatedSchema);

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();

        try
        {
            await ExecuteAsync(connection, $"CREATE SCHEMA {applicationSchemaIdentifier}");
            await ExecuteAsync(
                connection,
                $"CREATE TABLE {applicationSchemaIdentifier}.newer_object (id integer)"
            );
            await ExecuteAsync(connection, $"CREATE SCHEMA {unrelatedSchemaIdentifier}");
            await ExecuteAsync(
                connection,
                $"CREATE TABLE {unrelatedSchemaIdentifier}.keep_object (id integer)"
            );

            await using (
                var createLargeObject = new NpgsqlCommand("SELECT lo_create(0)", connection)
            )
            {
                largeObjectId = (uint)(await createLargeObject.ExecuteScalarAsync())!;
            }

            await PostgresApplicationSchemaResetter.ResetAsync(
                connection,
                applicationSchema,
                CancellationToken.None
            );

            await using var applicationObjectExists = new NpgsqlCommand(
                "SELECT to_regclass(@name) IS NOT NULL",
                connection
            );
            applicationObjectExists.Parameters.AddWithValue(
                "name",
                $"{applicationSchema}.newer_object"
            );
            (await applicationObjectExists.ExecuteScalarAsync()).Should().Be(false);

            await using var unrelatedObjectExists = new NpgsqlCommand(
                "SELECT to_regclass(@name) IS NOT NULL",
                connection
            );
            unrelatedObjectExists.Parameters.AddWithValue("name", $"{unrelatedSchema}.keep_object");
            (await unrelatedObjectExists.ExecuteScalarAsync()).Should().Be(true);

            await using var largeObjectExists = new NpgsqlCommand(
                "SELECT EXISTS (SELECT 1 FROM pg_largeobject_metadata WHERE oid = @oid)",
                connection
            );
            largeObjectExists.Parameters.AddWithValue("oid", NpgsqlDbType.Oid, largeObjectId.Value);
            (await largeObjectExists.ExecuteScalarAsync()).Should().Be(false);
        }
        finally
        {
            if (largeObjectId is not null)
            {
                await using var cleanupLargeObject = new NpgsqlCommand(
                    "SELECT lo_unlink(oid) FROM pg_largeobject_metadata WHERE oid = @oid",
                    connection
                );
                cleanupLargeObject.Parameters.AddWithValue(
                    "oid",
                    NpgsqlDbType.Oid,
                    largeObjectId.Value
                );
                await cleanupLargeObject.ExecuteNonQueryAsync();
            }

            await ExecuteAsync(
                connection,
                $"DROP SCHEMA IF EXISTS {applicationSchemaIdentifier} CASCADE"
            );
            await ExecuteAsync(
                connection,
                $"DROP SCHEMA IF EXISTS {unrelatedSchemaIdentifier} CASCADE"
            );
        }
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string commandText)
    {
        await using var command = new NpgsqlCommand(commandText, connection);
        await command.ExecuteNonQueryAsync();
    }
}
