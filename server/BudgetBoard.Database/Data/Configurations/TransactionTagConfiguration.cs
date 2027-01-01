using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class TransactionTagConfiguration : IEntityTypeConfiguration<TransactionTag>
{
    public void Configure(EntityTypeBuilder<TransactionTag> builder)
    {
        builder.HasKey(e => new { e.TransactionID, e.TagID });

        builder
            .HasOne(e => e.Transaction)
            .WithMany(t => t.TransactionTags)
            .HasForeignKey(e => e.TransactionID)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(e => e.Tag)
            .WithMany(t => t.TransactionTags)
            .HasForeignKey(e => e.TagID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("TransactionTag");
    }
}
