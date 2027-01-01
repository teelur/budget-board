using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AuthenticationAdminAuditEventConfiguration
    : IEntityTypeConfiguration<AuthenticationAdminAuditEvent>
{
    public void Configure(EntityTypeBuilder<AuthenticationAdminAuditEvent> builder)
    {
        builder.Property(e => e.Action).HasMaxLength(64).IsRequired();
        builder.Property(e => e.RequestIpAddress).HasMaxLength(64);
        builder.Property(e => e.Details).HasMaxLength(256);
        builder.HasIndex(e => e.CreatedAt);
        builder.HasIndex(e => e.TargetUserId);

        builder.ToTable("AuthenticationAdminAuditEvent");
    }
}
