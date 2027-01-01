using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class RuleActionConfiguration : IEntityTypeConfiguration<RuleAction>
{
    public void Configure(EntityTypeBuilder<RuleAction> builder)
    {
        builder
            .HasOne(e => e.Rule)
            .WithMany(r => r.Actions)
            .HasForeignKey(e => e.RuleID)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
