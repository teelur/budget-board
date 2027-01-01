using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class UserSettingsConfiguration : IEntityTypeConfiguration<UserSettings>
{
    public void Configure(EntityTypeBuilder<UserSettings> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithOne(u => u.UserSettings)
            .HasForeignKey<UserSettings>(e => e.UserID)
            .IsRequired();

        builder.ToTable("UserSettings");
    }
}
