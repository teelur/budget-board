using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class CategoryIconConfiguration : IEntityTypeConfiguration<CategoryIcon>
{
    public void Configure(EntityTypeBuilder<CategoryIcon> builder)
    {
        builder.Property(e => e.Icon).HasMaxLength(CategoryIcon.MaxIconLength).IsRequired();
        builder.HasIndex(e => new { e.UserID, e.Category }).IsUnique();

        builder
            .HasOne(e => e.User)
            .WithMany(u => u.TransactionCategoryIcons)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder.ToTable("TransactionCategoryIcon");
    }
}
