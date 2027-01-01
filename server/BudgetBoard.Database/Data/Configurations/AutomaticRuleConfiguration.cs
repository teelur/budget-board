using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AutomaticRuleConfiguration : IEntityTypeConfiguration<AutomaticRule>
{
    public void Configure(EntityTypeBuilder<AutomaticRule> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.AutomaticRules)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder.ToTable("AutomaticRule");
    }
}
