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

        modelBuilder.Entity<ApplicationUser>(u =>
        {
            u.HasIndex(e => e.NormalizedEmail)
                .IsUnique()
                .HasDatabaseName(NormalizedEmailIndexName);

            u.HasMany(e => e.Accounts)
                .WithOne(e => e.User)
                .HasForeignKey(e => e.UserID)
                .IsRequired();

            u.HasMany(e => e.Budgets)
                .WithOne(e => e.User)
                .HasForeignKey(e => e.UserID)
                .IsRequired();

            u.HasMany(e => e.Goals).WithOne(e => e.User).HasForeignKey(e => e.UserID).IsRequired();
            u.HasMany(e => e.TransactionCategories)
                .WithOne(e => e.User)
                .HasForeignKey(e => e.UserID);
            u.HasMany(e => e.TransactionCategoryIcons)
                .WithOne(e => e.User)
                .HasForeignKey(e => e.UserID)
                .IsRequired();
            u.HasMany(e => e.Tags).WithOne(e => e.User).HasForeignKey(e => e.UserID).IsRequired();

            u.HasOne(e => e.UserSettings)
                .WithOne(e => e.User)
                .HasForeignKey<UserSettings>(e => e.UserID)
                .IsRequired();

            u.HasMany(e => e.AutomaticRules)
                .WithOne(e => e.User)
                .HasForeignKey(e => e.UserID)
                .IsRequired();

            u.HasMany(e => e.Assets).WithOne(e => e.User).HasForeignKey(e => e.UserID).IsRequired();

            u.HasMany(e => e.WidgetSettings)
                .WithOne(e => e.User)
                .HasForeignKey(e => e.UserID)
                .IsRequired();

            u.ToTable("User");
        });

        modelBuilder.Entity<AuthenticationAdminAuditEvent>(audit =>
        {
            audit.Property(e => e.Action).HasMaxLength(64).IsRequired();
            audit.Property(e => e.RequestIpAddress).HasMaxLength(64);
            audit.Property(e => e.Details).HasMaxLength(256);
            audit.HasIndex(e => e.CreatedAt);
            audit.HasIndex(e => e.TargetUserId);
            audit.ToTable("AuthenticationAdminAuditEvent");
        });

        modelBuilder.Entity<ConsumedExternalProvisioningNonce>(nonce =>
        {
            nonce.HasKey(e => e.NonceHash).HasName("PK_ConsumedExternalProvisioningNonce");
            nonce.Property(e => e.NonceHash).HasMaxLength(64).IsRequired();
            nonce.Property(e => e.ExpiresAt).IsRequired();
            nonce.HasIndex(e => e.ExpiresAt);
            nonce.ToTable("ConsumedExternalProvisioningNonce");
        });

        modelBuilder.Entity<Account>(
            (a) =>
            {
                a.HasMany(e => e.Transactions)
                    .WithOne(e => e.Account)
                    .HasForeignKey(e => e.AccountID);

                a.HasMany(e => e.RecurringRules)
                    .WithOne(e => e.Account)
                    .HasForeignKey(e => e.AccountID);

                a.HasMany(e => e.Balances).WithOne(e => e.Account).HasForeignKey(e => e.AccountID);

                a.ToTable("Account");
            }
        );

        modelBuilder.Entity<AccountType>().ToTable("AccountType");

        modelBuilder.Entity<Transaction>().ToTable("Transaction");

        modelBuilder.Entity<RecurringRule>(r =>
        {
            r.Property(e => e.Cadence).HasColumnType("jsonb").IsRequired();
            r.Property(e => e.AmountMode).HasConversion<string>().HasMaxLength(32).IsRequired();
            r.HasOne(e => e.User)
                .WithMany(e => e.RecurringRules)
                .HasForeignKey(e => e.UserID)
                .OnDelete(DeleteBehavior.Cascade);
            r.HasOne(e => e.Account)
                .WithMany(e => e.RecurringRules)
                .HasForeignKey(e => e.AccountID)
                .OnDelete(DeleteBehavior.Cascade);
            r.HasIndex(e => new { e.UserID, e.IsActive });
            r.HasIndex(e => e.AccountID);
            if (Database.IsNpgsql())
            {
                r.ToTable(
                    "RecurringRule",
                    table =>
                        table.HasCheckConstraint(
                            "CK_RecurringRule_Cadence_IsObject",
                            "jsonb_typeof(\"Cadence\") = 'object'"
                        )
                );
            }
            else
            {
                r.ToTable("RecurringRule");
            }
        });

        modelBuilder.Entity<Transaction>(t =>
        {
            t.HasOne(e => e.RecurringRule)
                .WithMany(e => e.Transactions)
                .HasForeignKey(e => e.RecurringRuleID)
                .OnDelete(DeleteBehavior.SetNull);
            t.HasIndex(e => e.RecurringRuleID);
            t.Property(e => e.RecurringLinkSource).HasConversion<string>().HasMaxLength(32);
        });

        modelBuilder.Entity<RecurringRuleExclusion>(e =>
        {
            e.HasKey(x => new { x.RecurringRuleID, x.TransactionID });
            e.HasOne(x => x.RecurringRule)
                .WithMany(x => x.Exclusions)
                .HasForeignKey(x => x.RecurringRuleID)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Transaction)
                .WithMany()
                .HasForeignKey(x => x.TransactionID)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TransactionID);
            e.ToTable("RecurringRuleExclusion");
        });

        modelBuilder.Entity<RecurringRuleSkip>(s =>
        {
            s.HasKey(x => new { x.RecurringRuleID, x.DueDate });
            s.HasOne(x => x.RecurringRule)
                .WithMany(x => x.Skips)
                .HasForeignKey(x => x.RecurringRuleID)
                .OnDelete(DeleteBehavior.Cascade);
            s.ToTable("RecurringRuleSkip");
        });

        modelBuilder.Entity<TransactionLink>(l =>
        {
            l.HasOne(e => e.SourceTransaction)
                .WithOne(e => e.SourceTransactionLink)
                .HasForeignKey<TransactionLink>(e => e.SourceTransactionID)
                .OnDelete(DeleteBehavior.Cascade);
            l.HasOne(e => e.TargetTransaction)
                .WithOne(e => e.TargetTransactionLink)
                .HasForeignKey<TransactionLink>(e => e.TargetTransactionID)
                .OnDelete(DeleteBehavior.Cascade);
            l.HasIndex(e => e.SourceTransactionID).IsUnique();
            l.HasIndex(e => e.TargetTransactionID).IsUnique();
            l.ToTable("TransactionLink");
        });

        modelBuilder.Entity<TransactionImportJob>(j =>
        {
            j.Property(e => e.Payload).HasColumnType("jsonb");
            j.Property(e => e.Status).HasMaxLength(32).IsRequired();
            j.Property(e => e.IdempotencyKey)
                .HasMaxLength(TransactionImportJob.MaxIdempotencyKeyLength);
            j.HasIndex(e => new { e.Status, e.LeaseExpiresAt });
            j.HasIndex(e => new { e.UserID, e.CreatedAt });
            j.HasIndex(e => new { e.UserID, e.IdempotencyKey }).IsUnique();
            j.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserID)
                .OnDelete(DeleteBehavior.Cascade);
            j.ToTable("TransactionImportJob");
        });

        modelBuilder.Entity<NotificationDestination>(destination =>
        {
            destination.Property(d => d.Name).HasMaxLength(100).IsRequired();
            destination.Property(d => d.Provider).HasMaxLength(32).IsRequired();
            destination.Property(d => d.Enabled).HasDefaultValue(true).IsRequired();
            destination.HasIndex(d => d.UserID);
            destination.HasOne(d => d.User)
                .WithMany()
                .HasForeignKey(d => d.UserID)
                .OnDelete(DeleteBehavior.Cascade);
            destination.ToTable("NotificationDestination");
        });

        modelBuilder.Entity<InboxNotification>(notification =>
        {
            notification.Property(n => n.Type).HasMaxLength(64).IsRequired();
            notification.Property(n => n.Message).IsRequired();
            if (Database.IsNpgsql())
            {
                notification.Property(n => n.TransactionSummary).HasColumnType("jsonb");
            }
            notification.HasIndex(n => new { n.UserID, n.CreatedAt, n.ID });
            notification.HasIndex(n => new { n.UserID, n.ReadAt });
            notification.HasOne(n => n.User)
                .WithMany()
                .HasForeignKey(n => n.UserID)
                .OnDelete(DeleteBehavior.Cascade);
            notification.ToTable("InboxNotification");
        });

        modelBuilder.Entity<DisabledInboxEvent>(preference =>
        {
            preference.HasKey(p => new { p.UserID, p.EventType });
            preference.Property(p => p.EventType).HasMaxLength(64);
            preference.HasOne(p => p.User)
                .WithMany()
                .HasForeignKey(p => p.UserID)
                .OnDelete(DeleteBehavior.Cascade);
            preference.ToTable("DisabledInboxEvent");
        });

        modelBuilder.Entity<AppUpdateNotificationState>(state =>
        {
            state.HasKey(s => new { s.UserID, s.Channel });
            state.Property(s => s.Channel).HasMaxLength(16);
            state.Property(s => s.LatestVersion).HasMaxLength(128);
            state
                .HasOne(s => s.User)
                .WithMany()
                .HasForeignKey(s => s.UserID)
                .OnDelete(DeleteBehavior.Cascade);
            state.ToTable("AppUpdateNotificationState");
        });

        modelBuilder.Entity<Tag>(t =>
        {
            t.Property(e => e.Value).HasMaxLength(Tag.MaxValueLength).IsRequired();
            t.Property(e => e.NormalizedValue).HasMaxLength(Tag.MaxValueLength).IsRequired();
            t.HasIndex(e => new { e.UserID, e.NormalizedValue }).IsUnique();
            t.ToTable("Tag");
        });

        modelBuilder.Entity<TransactionTag>(t =>
        {
            t.HasKey(e => new { e.TransactionID, e.TagID });
            t.HasOne(e => e.Transaction)
                .WithMany(e => e.TransactionTags)
                .HasForeignKey(e => e.TransactionID)
                .OnDelete(DeleteBehavior.Cascade);
            t.HasOne(e => e.Tag)
                .WithMany(e => e.TransactionTags)
                .HasForeignKey(e => e.TagID)
                .OnDelete(DeleteBehavior.Cascade);
            t.ToTable("TransactionTag");
        });

        modelBuilder.Entity<Budget>().ToTable("Budget");

        modelBuilder.Entity<Goal>(
            (g) =>
            {
                g.HasMany(e => e.Accounts).WithMany(e => e.Goals);

                // A category linked to a goal can only be removed by deleting the goal.
                g.HasOne(e => e.Category)
                    .WithMany()
                    .HasForeignKey(e => e.CategoryID)
                    .OnDelete(DeleteBehavior.NoAction);

                g.ToTable("Goal");
            }
        );

        modelBuilder.Entity<Balance>().ToTable("Balance");

        modelBuilder.Entity<Category>().ToTable("TransactionCategory");

        modelBuilder.Entity<CategoryIcon>(i =>
        {
            i.Property(e => e.Icon).HasMaxLength(CategoryIcon.MaxIconLength).IsRequired();
            i.HasIndex(e => new { e.UserID, e.Category }).IsUnique();
            i.ToTable("TransactionCategoryIcon");
        });

        modelBuilder.Entity<Institution>(
            (i) =>
            {
                i.HasMany(e => e.Accounts)
                    .WithOne(e => e.Institution)
                    .HasForeignKey(e => e.InstitutionID);

                i.ToTable("Institution");
            }
        );

        modelBuilder.Entity<UserSettings>().ToTable("UserSettings");

        modelBuilder.Entity<AutomaticRule>(r =>
        {
            r.ToTable("AutomaticRule");
        });

        modelBuilder.Entity<RuleParameterBase>(p =>
        {
            p.ToTable("RuleParameter");
            p.HasDiscriminator<string>("ParameterKind")
                .HasValue<RuleCondition>("Condition")
                .HasValue<RuleAction>("Action");
        });

        modelBuilder.Entity<RuleCondition>(c =>
        {
            c.HasOne(e => e.Rule)
                .WithMany(r => r.Conditions)
                .HasForeignKey(e => e.RuleID)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RuleAction>(a =>
        {
            a.HasOne(e => e.Rule)
                .WithMany(r => r.Actions)
                .HasForeignKey(e => e.RuleID)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Asset>(a =>
        {
            a.HasMany(e => e.Values).WithOne(e => e.Asset).HasForeignKey(e => e.AssetID);

            a.ToTable("Asset");
        });

        modelBuilder.Entity<AssetType>().ToTable("AssetType");

        modelBuilder.Entity<Value>().ToTable("Value");

        modelBuilder.Entity<WidgetSettings>(w =>
        {
            w.Property(e => e.Configuration).HasColumnType("jsonb");
            w.ToTable("WidgetSettings");
        });

        modelBuilder.Entity<SimpleFinOrganization>().ToTable("SimpleFinOrganization");

        modelBuilder.Entity<SimpleFinAccount>(a =>
        {
            a.HasOne(e => e.Organization)
                .WithMany(e => e.Accounts)
                .HasForeignKey(e => e.OrganizationId);

            a.HasOne(e => e.LinkedAccount)
                .WithOne(e => e.SimpleFinAccount)
                .HasForeignKey<SimpleFinAccount>(e => e.LinkedAccountId);

            a.ToTable("SimpleFinAccount");
        });

        modelBuilder.Entity<LunchFlowAccount>(a =>
        {
            a.HasOne(e => e.LinkedAccount)
                .WithOne(e => e.LunchFlowAccount)
                .HasForeignKey<LunchFlowAccount>(e => e.LinkedAccountId);

            a.ToTable("LunchFlowAccount");
        });

        modelBuilder.UseIdentityColumns();
    }

    // https://www.postgresql.org/docs/current/lo-interfaces.html
    public async Task<long> WriteLargeObjectAsync(long objectId, byte[] data)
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
    public async Task<byte[]?> ReadLargeObjectAsync(long objectId)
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
