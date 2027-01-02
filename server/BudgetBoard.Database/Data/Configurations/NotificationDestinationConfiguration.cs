using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class NotificationDestinationConfiguration
    : IEntityTypeConfiguration<NotificationDestination>
{
    public void Configure(EntityTypeBuilder<NotificationDestination> builder)
    {
        builder.Property(e => e.Name).HasMaxLength(100).IsRequired();
        builder
            .Property(e => e.Provider)
            .HasConversion(new EnumTextConverter<NotificationDestinationProvider>())
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(e => e.Enabled).HasDefaultValue(true).IsRequired();
        builder.HasIndex(e => e.UserID);

        builder
            .HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("NotificationDestination");
    }
}
