using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class RecurringRuleConfiguration : IEntityTypeConfiguration<RecurringRule>
{
    public void Configure(EntityTypeBuilder<RecurringRule> builder)
    {
        builder.Property(e => e.Cadence).HasColumnType("jsonb").IsRequired();
        builder.Property(e => e.AmountMode).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder
            .HasOne(e => e.User)
            .WithMany(u => u.RecurringRules)
            .HasForeignKey(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder
            .HasOne(e => e.Account)
            .WithMany(a => a.RecurringRules)
            .HasForeignKey(e => e.AccountID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => new { e.UserID, e.IsActive });
        builder.HasIndex(e => e.AccountID);

        builder.ToTable("RecurringRule");
    }
}
