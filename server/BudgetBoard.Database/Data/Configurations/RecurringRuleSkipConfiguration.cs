using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class RecurringRuleSkipConfiguration : IEntityTypeConfiguration<RecurringRuleSkip>
{
    public void Configure(EntityTypeBuilder<RecurringRuleSkip> builder)
    {
        builder.HasKey(e => new { e.RecurringRuleID, e.DueDate });

        builder
            .HasOne(e => e.RecurringRule)
            .WithMany(r => r.Skips)
            .HasForeignKey(e => e.RecurringRuleID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("RecurringRuleSkip");
    }
}
