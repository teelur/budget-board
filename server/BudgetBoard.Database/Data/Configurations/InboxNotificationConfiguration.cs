using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class InboxNotificationConfiguration : IEntityTypeConfiguration<InboxNotification>
{
    public void Configure(EntityTypeBuilder<InboxNotification> builder)
    {
        builder.Property(e => e.Type).HasMaxLength(64).IsRequired();
        builder.Property(e => e.Message).IsRequired();
        builder.HasIndex(e => new
        {
            e.UserID,
            e.CreatedAt,
            e.ID,
        });
        builder.HasIndex(e => new { e.UserID, e.ReadAt });

        builder
            .HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("InboxNotification");
    }
}
