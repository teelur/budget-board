using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class DisabledInboxEventConfiguration : IEntityTypeConfiguration<DisabledInboxEvent>
{
    public void Configure(EntityTypeBuilder<DisabledInboxEvent> builder)
    {
        builder.HasKey(e => new { e.UserID, e.EventType });
        builder.Property(e => e.EventType).HasMaxLength(64);

        builder
            .HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("DisabledInboxEvent");
    }
}
