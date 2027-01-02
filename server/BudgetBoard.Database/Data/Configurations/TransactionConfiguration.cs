using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class TransactionConfiguration : IEntityTypeConfiguration<Transaction>
{
    public void Configure(EntityTypeBuilder<Transaction> builder)
    {
        builder
            .HasOne(e => e.Account)
            .WithMany(a => a.Transactions)
            .HasForeignKey(e => e.AccountID);

        builder
            .HasOne(e => e.RecurringRule)
            .WithMany(r => r.Transactions)
            .HasForeignKey(e => e.RecurringRuleID)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(e => e.RecurringRuleID);
        builder.Property(e => e.RecurringLinkSource).HasConversion<string>().HasMaxLength(32);

        // Deleting and restoring move money in the account's balances. Checking the value that was
        // loaded makes the second of two simultaneous requests fail instead of moving it again.
        builder.Property(e => e.Deleted).IsConcurrencyToken();

        builder.Property(e => e.Source).HasConversion(new EnumTextConverter<TransactionSource>());
        builder.ToTable("Transaction");
    }
}
