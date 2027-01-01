using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class TransactionLinkConfiguration : IEntityTypeConfiguration<TransactionLink>
{
    public void Configure(EntityTypeBuilder<TransactionLink> builder)
    {
        builder
            .HasOne(e => e.SourceTransaction)
            .WithOne(t => t.SourceTransactionLink)
            .HasForeignKey<TransactionLink>(e => e.SourceTransactionID)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(e => e.TargetTransaction)
            .WithOne(t => t.TargetTransactionLink)
            .HasForeignKey<TransactionLink>(e => e.TargetTransactionID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => e.SourceTransactionID).IsUnique();
        builder.HasIndex(e => e.TargetTransactionID).IsUnique();

        builder.ToTable("TransactionLink");
    }
}
