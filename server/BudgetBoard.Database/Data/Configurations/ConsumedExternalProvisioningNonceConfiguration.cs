using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class ConsumedExternalProvisioningNonceConfiguration
    : IEntityTypeConfiguration<ConsumedExternalProvisioningNonce>
{
    public void Configure(EntityTypeBuilder<ConsumedExternalProvisioningNonce> builder)
    {
        builder.HasKey(e => e.NonceHash).HasName("PK_ConsumedExternalProvisioningNonce");
        builder.Property(e => e.NonceHash).HasMaxLength(64).IsRequired();
        builder.Property(e => e.ExpiresAt).IsRequired();
        builder.HasIndex(e => e.ExpiresAt);

        builder.ToTable("ConsumedExternalProvisioningNonce");
    }
}
