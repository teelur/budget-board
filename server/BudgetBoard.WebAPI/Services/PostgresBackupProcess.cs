using System.ComponentModel;
using System.Diagnostics;
using Npgsql;

namespace BudgetBoard.WebAPI.Services;

public sealed class PostgresBackupProcess(NpgsqlConnectionStringBuilder connectionString)
    : IPostgresBackupProcess
{
    private const string ApplicationSchema = "public";

    public Task CreateBackupAsync(string outputPath, CancellationToken cancellationToken) =>
        RunCommandAsync(
            "pg_dump",
            [
                "--format=custom",
                "--no-password",
                "--file",
                outputPath,
                .. ConnectionArguments(),
            ],
            cancellationToken
        );

    public Task ValidateBackupAsync(string archivePath, CancellationToken cancellationToken) =>
        RunCommandAsync("pg_restore", ["--list", archivePath], cancellationToken);

    public async Task RestoreBackupAsync(
        string archivePath,
        CancellationToken cancellationToken
    )
    {
        await using (var connection = new NpgsqlConnection(connectionString.ConnectionString))
        {
            await connection.OpenAsync(cancellationToken);
            await PostgresApplicationSchemaResetter.ResetAsync(
                connection,
                ApplicationSchema,
                cancellationToken
            );
        }

        await RunCommandAsync(
            "pg_restore",
            [
                "--clean",
                "--if-exists",
                "--no-owner",
                "--no-acl",
                "--exit-on-error",
                "--single-transaction",
                "--no-password",
                .. ConnectionArguments(),
                archivePath,
            ],
            cancellationToken
        );
    }

    private List<string> ConnectionArguments()
    {
        var args = new List<string>
        {
            "--host",
            connectionString.Host
                ?? throw new InvalidOperationException("The database host is not configured."),
            "--port",
            connectionString.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--username",
            connectionString.Username
                ?? throw new InvalidOperationException("The database user is not configured."),
            "--dbname",
            connectionString.Database
                ?? throw new InvalidOperationException("The database name is not configured."),
        };
        return args;
    }

    private async Task RunCommandAsync(
        string command,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    )
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = command,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (!string.IsNullOrEmpty(connectionString.Password))
        {
            startInfo.Environment["PGPASSWORD"] = connectionString.Password;
        }
        startInfo.Environment["PGSSLMODE"] = GetSslMode(connectionString.SslMode);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new PostgresBackupCommandException("database_tool_unavailable");
            }
        }
        catch (Win32Exception)
        {
            throw new PostgresBackupCommandException("database_tool_unavailable");
        }

        var standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var standardError = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            await Task.WhenAll(standardOutput, standardError);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // The process exited between the check and the kill request.
                }
            }

            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        if (process.ExitCode != 0)
        {
            throw new PostgresBackupCommandException("database_command_failed");
        }
    }

    private static string GetSslMode(SslMode sslMode) =>
        sslMode switch
        {
            SslMode.Disable => "disable",
            SslMode.Allow => "allow",
            SslMode.Prefer => "prefer",
            SslMode.Require => "require",
            SslMode.VerifyCA => "verify-ca",
            SslMode.VerifyFull => "verify-full",
            _ => throw new ArgumentOutOfRangeException(nameof(sslMode)),
        };
}

internal static class PostgresApplicationSchemaResetter
{
    public static async Task ResetAsync(
        NpgsqlConnection connection,
        string schemaName,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(schemaName);

        using var commandBuilder = new NpgsqlCommandBuilder();
        var schemaIdentifier = commandBuilder.QuoteIdentifier(schemaName);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        await using (var dropSchema = new NpgsqlCommand(
            $"DROP SCHEMA IF EXISTS {schemaIdentifier} CASCADE",
            connection,
            transaction
        ))
        {
            await dropSchema.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var dropLargeObjects = new NpgsqlCommand(
            "SELECT lo_unlink(oid) FROM pg_largeobject_metadata",
            connection,
            transaction
        ))
        {
            await dropLargeObjects.ExecuteNonQueryAsync(cancellationToken);
        }

        await using (var createSchema = new NpgsqlCommand(
            $"CREATE SCHEMA {schemaIdentifier}",
            connection,
            transaction
        ))
        {
            await createSchema.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}

public sealed class PostgresBackupCommandException(string failureCode)
    : InvalidOperationException(failureCode)
{
    public string FailureCode { get; } = failureCode;
}
