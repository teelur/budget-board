using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class TransactionImportJobConfiguration
    : IEntityTypeConfiguration<TransactionImportJob>
{
    public void Configure(EntityTypeBuilder<TransactionImportJob> builder)
    {
        builder.Property(e => e.Payload).HasColumnType("jsonb");
        builder
            .Property(e => e.Status)
            .HasConversion(new EnumTextConverter<TransactionImportJobStatus>())
            .HasMaxLength(32)
            .IsRequired();
        builder
            .Property(e => e.IdempotencyKey)
            .HasMaxLength(TransactionImportJob.MaxIdempotencyKeyLength);
        builder.HasIndex(e => new { e.Status, e.LeaseExpiresAt });
        builder.HasIndex(e => new { e.UserID, e.CreatedAt });
        builder.HasIndex(e => new { e.UserID, e.IdempotencyKey }).IsUnique();

        builder
            .HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("TransactionImportJob");
    }
}
