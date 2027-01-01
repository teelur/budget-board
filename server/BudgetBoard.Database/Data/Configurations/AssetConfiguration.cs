using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AssetConfiguration : IEntityTypeConfiguration<Asset>
{
    public void Configure(EntityTypeBuilder<Asset> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.Assets)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder.ToTable("Asset");
    }
}
