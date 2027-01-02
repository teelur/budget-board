using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AutoCategorizerModelConfiguration
    : IEntityTypeConfiguration<AutoCategorizerModel>
{
    public void Configure(EntityTypeBuilder<AutoCategorizerModel> builder)
    {
        builder.HasKey(e => e.UserID);

        builder
            .HasOne(e => e.User)
            .WithOne()
            .HasForeignKey<AutoCategorizerModel>(e => e.UserID)
            .OnDelete(DeleteBehavior.Cascade);

        builder.ToTable("AutoCategorizerModel");
    }
}
