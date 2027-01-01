using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder
            .HasIndex(e => e.NormalizedEmail)
            .IsUnique()
            .HasDatabaseName(UserDataContext.NormalizedEmailIndexName);

        builder.ToTable("User");
    }
}
