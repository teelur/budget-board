using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class GoalConfiguration : IEntityTypeConfiguration<Goal>
{
    public void Configure(EntityTypeBuilder<Goal> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.Goals)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder.HasMany(e => e.Accounts).WithMany(a => a.Goals);

        // A category linked to a goal can only be removed by deleting the goal.
        builder
            .HasOne(e => e.Category)
            .WithMany()
            .HasForeignKey(e => e.CategoryID)
            .OnDelete(DeleteBehavior.NoAction);

        builder
            .Property(e => e.PayoffStrategy)
            .HasConversion(new EnumTextConverter<GoalPayoffStrategy>());
        builder.ToTable("Goal");
    }
}
