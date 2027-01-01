using BudgetBoard.Database.Interfaces;
using BudgetBoard.Database.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BudgetBoard.Database.Data;

/// <summary>
/// Represents the Entity Framework Core database context for user-related data and entities in the budgeting application.
/// </summary>
public class UserDataContext(DbContextOptions<UserDataContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options),
        ILargeObjectStore
{
    public const string NormalizedEmailIndexName = "EmailIndex";

    // Constants needed for handling Postgres Large Objects
    // https://github.com/postgres/postgres/blob/master/src/include/libpq/libpq-fs.h
    private const int INV_WRITE = 0x00020000;
    private const int INV_READ = 0x00040000;

    public DbSet<ApplicationUser> ApplicationUsers { get; set; }
    public DbSet<AuthenticationAdminAuditEvent> AuthenticationAdminAuditEvents { get; set; }
    public DbSet<ConsumedExternalProvisioningNonce> ConsumedExternalProvisioningNonces { get; set; }
    public DbSet<Account> Accounts { get; set; }
    public DbSet<AccountType> AccountTypes { get; set; }
    public DbSet<Transaction> Transactions { get; set; }
    public DbSet<TransactionLink> TransactionLinks { get; set; }
    public DbSet<RecurringRule> RecurringRules { get; set; }
    public DbSet<RecurringRuleExclusion> RecurringRuleExclusions { get; set; }
    public DbSet<RecurringRuleSkip> RecurringRuleSkips { get; set; }
    public DbSet<Tag> Tags { get; set; }
    public DbSet<TransactionTag> TransactionTags { get; set; }
    public DbSet<Budget> Budgets { get; set; }
    public DbSet<Goal> Goals { get; set; }
    public DbSet<Balance> Balances { get; set; }
    public DbSet<Category> TransactionCategories { get; set; }
    public DbSet<CategoryIcon> TransactionCategoryIcons { get; set; }
    public DbSet<Institution> Institutions { get; set; }
    public DbSet<UserSettings> UserSettings { get; set; }
    public DbSet<AutomaticRule> AutomaticRules { get; set; }
    public DbSet<RuleParameterBase> RuleParameters { get; set; }
    public DbSet<RuleCondition> RuleConditions { get; set; }
    public DbSet<RuleAction> RuleActions { get; set; }
    public DbSet<Asset> Assets { get; set; }
    public DbSet<AssetType> AssetTypes { get; set; }
    public DbSet<Value> Values { get; set; }
    public DbSet<WidgetSettings> WidgetSettings { get; set; }
    public DbSet<SimpleFinOrganization> SimpleFinOrganizations { get; set; }
    public DbSet<SimpleFinAccount> SimpleFinAccounts { get; set; }
    public DbSet<LunchFlowAccount> LunchFlowAccounts { get; set; }
    public DbSet<TransactionImportJob> TransactionImportJobs { get; set; }
    public DbSet<NotificationDestination> NotificationDestinations { get; set; }
    public DbSet<InboxNotification> InboxNotifications { get; set; }
    public DbSet<DisabledInboxEvent> DisabledInboxEvents { get; set; }
    public DbSet<AppUpdateNotificationState> AppUpdateNotificationStates { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Each entity is mapped by its own class in the Configurations folder.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UserDataContext).Assembly);

        if (Database.IsNpgsql())
        {
            ApplyPostgresConfiguration(modelBuilder);
        }

        modelBuilder.UseIdentityColumns();
    }

    // Mapping that other providers cannot create.
    private static void ApplyPostgresConfiguration(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<RecurringRule>()
            .ToTable(table =>
                table.HasCheckConstraint(
                    "CK_RecurringRule_Cadence_IsObject",
                    "jsonb_typeof(\"Cadence\") = 'object'"
                )
            );
        modelBuilder
            .Entity<InboxNotification>()
            .Property(e => e.TransactionSummary)
            .HasColumnType("jsonb");
    }

    // https://www.postgresql.org/docs/current/lo-interfaces.html
    async Task<long> ILargeObjectStore.WriteLargeObjectAsync(long objectId, byte[] data)
    {
        var conn = (NpgsqlConnection)Database.GetDbConnection();

        await conn.OpenAsync();
        using var transaction = await conn.BeginTransactionAsync();

        try
        {
            // 1. Delete the large object if it already exists
            if (objectId != 0)
            {
                using var unlinkCmd = new NpgsqlCommand(
                    "SELECT lo_unlink(@oid)",
                    conn,
                    transaction
                );
                unlinkCmd.Parameters.AddWithValue("oid", objectId);
                await unlinkCmd.ExecuteNonQueryAsync();
            }

            // 2. Create the new large object
            using var createCmd = new NpgsqlCommand("SELECT lo_create(0)", conn, transaction);
            objectId = Convert.ToInt64(await createCmd.ExecuteScalarAsync());

            // 3. Open - Returns a file descriptor (fd) for the specific OID
            using var openCmd = new NpgsqlCommand("SELECT lo_open(@oid, @mode)", conn, transaction);
            openCmd.Parameters.AddWithValue("oid", objectId);
            openCmd.Parameters.AddWithValue("mode", INV_READ | INV_WRITE);
            int fd = (int)(
                await openCmd.ExecuteScalarAsync()
                ?? throw new InvalidOperationException("lo_open returned null")
            );

            try
            {
                // 4. Write - Use lo_write(fd, data)
                using var writeCmd = new NpgsqlCommand(
                    "SELECT lowrite(@fd, @data)",
                    conn,
                    transaction
                );
                writeCmd.Parameters.AddWithValue("fd", fd);
                writeCmd.Parameters.AddWithValue("data", data);
                await writeCmd.ExecuteNonQueryAsync();
            }
            finally
            {
                // 5. Close the file descriptor
                using var closeCmd = new NpgsqlCommand("SELECT lo_close(@fd)", conn, transaction);
                closeCmd.Parameters.AddWithValue("fd", fd);
                await closeCmd.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
        finally
        {
            await conn.CloseAsync();
        }

        return objectId;
    }

    // https://www.postgresql.org/docs/current/lo-interfaces.html
    async Task<byte[]?> ILargeObjectStore.ReadLargeObjectAsync(long objectId)
    {
        var conn = (NpgsqlConnection)Database.GetDbConnection();

        await conn.OpenAsync();
        using var memoryStream = new MemoryStream();

        using var transaction = await conn.BeginTransactionAsync();

        try
        {
            // 1. Open - Returns a file descriptor (fd) for the specific OID
            using var openCmd = new NpgsqlCommand("SELECT lo_open(@oid, @mode)", conn, transaction);
            openCmd.Parameters.AddWithValue("oid", objectId);
            openCmd.Parameters.AddWithValue("mode", INV_READ | INV_WRITE);
            int fd = (int)(
                await openCmd.ExecuteScalarAsync()
                ?? throw new InvalidOperationException("lo_open returned null")
            );

            try
            {
                // 2. Read in chunks using lo_read
                int bufferSize = 8192;
                byte[]? buffer;
                bool eof = false;

                while (!eof)
                {
                    await using (
                        var readCmd = new NpgsqlCommand(
                            "SELECT loread(@fd, @len)",
                            conn,
                            transaction
                        )
                    )
                    {
                        readCmd.Parameters.AddWithValue("fd", fd);
                        readCmd.Parameters.AddWithValue("len", bufferSize);

                        buffer = (byte[]?)await readCmd.ExecuteScalarAsync();
                        if (buffer == null || buffer.Length == 0)
                        {
                            eof = true;
                        }
                        else
                        {
                            // Process the chunk (e.g., write to a file or stream)
                            await memoryStream.WriteAsync(buffer);
                        }
                    }
                }
            }
            finally
            {
                // 4. Close the file descriptor
                using var closeCmd = new NpgsqlCommand("SELECT lo_close(@fd)", conn, transaction);
                closeCmd.Parameters.AddWithValue("fd", fd);
                await closeCmd.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
        finally
        {
            await conn.CloseAsync();
        }

        return memoryStream.ToArray();
    }
}
