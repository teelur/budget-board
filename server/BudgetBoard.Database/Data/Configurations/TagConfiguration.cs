using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.Property(e => e.Value).HasMaxLength(Tag.MaxValueLength).IsRequired();
        builder.Property(e => e.NormalizedValue).HasMaxLength(Tag.MaxValueLength).IsRequired();
        builder.HasIndex(e => new { e.UserID, e.NormalizedValue }).IsUnique();

        builder.HasOne(e => e.User).WithMany(u => u.Tags).HasForeignKey(e => e.UserID).IsRequired();

        builder.ToTable("Tag");
    }
}
