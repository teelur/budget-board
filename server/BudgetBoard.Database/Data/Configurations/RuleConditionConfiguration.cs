using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class RuleConditionConfiguration : IEntityTypeConfiguration<RuleCondition>
{
    public void Configure(EntityTypeBuilder<RuleCondition> builder)
    {
        builder
            .HasOne(e => e.Rule)
            .WithMany(r => r.Conditions)
            .HasForeignKey(e => e.RuleID)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
