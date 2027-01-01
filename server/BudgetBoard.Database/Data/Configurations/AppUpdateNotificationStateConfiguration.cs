using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AppUpdateNotificationStateConfiguration
    : IEntityTypeConfiguration<AppUpdateNotificationState>
{
    public void Configure(EntityTypeBuilder<AppUpdateNotificationState> builder)
    {
        builder.HasKey(e => new { e.UserID, e.Channel });
        builder.Property(e => e.Channel).HasMaxLength(16);
        builder.Property(e => e.LatestVersion).HasMaxLength(128);

        builder
            .HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("AppUpdateNotificationState");
    }
}
