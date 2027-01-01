using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class WidgetSettingsConfiguration : IEntityTypeConfiguration<WidgetSettings>
{
    public void Configure(EntityTypeBuilder<WidgetSettings> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.WidgetSettings)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder.Property(e => e.Configuration).HasColumnType("jsonb");

        builder.ToTable("WidgetSettings");
    }
}
