using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class BudgetConfiguration : IEntityTypeConfiguration<Budget>
{
    public void Configure(EntityTypeBuilder<Budget> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.Budgets)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder.ToTable("Budget");
    }
}
