using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.TransactionCategories)
            .HasForeignKey(e => e.UserID);

        builder.ToTable("TransactionCategory");
    }
}
