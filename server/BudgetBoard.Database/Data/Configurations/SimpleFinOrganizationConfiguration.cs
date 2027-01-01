using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class SimpleFinOrganizationConfiguration
    : IEntityTypeConfiguration<SimpleFinOrganization>
{
    public void Configure(EntityTypeBuilder<SimpleFinOrganization> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.SimpleFinOrganizations)
            .HasForeignKey(e => e.UserID);

        builder.ToTable("SimpleFinOrganization");
    }
}
