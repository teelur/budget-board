using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class SimpleFinAccountConfiguration : IEntityTypeConfiguration<SimpleFinAccount>
{
    public void Configure(EntityTypeBuilder<SimpleFinAccount> builder)
    {
        builder.HasOne(e => e.User).WithMany(u => u.SimpleFinAccounts).HasForeignKey(e => e.UserID);

        builder
            .HasOne(e => e.Organization)
            .WithMany(o => o.Accounts)
            .HasForeignKey(e => e.OrganizationId);

        builder
            .HasOne(e => e.LinkedAccount)
            .WithOne(a => a.SimpleFinAccount)
            .HasForeignKey<SimpleFinAccount>(e => e.LinkedAccountId);

        builder.ToTable("SimpleFinAccount");
    }
}
