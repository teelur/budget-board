using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class RecurringRuleExclusionConfiguration
    : IEntityTypeConfiguration<RecurringRuleExclusion>
{
    public void Configure(EntityTypeBuilder<RecurringRuleExclusion> builder)
    {
        builder.HasKey(e => new { e.RecurringRuleID, e.TransactionID });

        builder
            .HasOne(e => e.RecurringRule)
            .WithMany(r => r.Exclusions)
            .HasForeignKey(e => e.RecurringRuleID)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(e => e.Transaction)
            .WithMany()
            .HasForeignKey(e => e.TransactionID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => e.TransactionID);

        builder.ToTable("RecurringRuleExclusion");
    }
}
