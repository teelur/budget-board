using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class LunchFlowAccountConfiguration : IEntityTypeConfiguration<LunchFlowAccount>
{
    public void Configure(EntityTypeBuilder<LunchFlowAccount> builder)
    {
        builder.HasOne(e => e.User).WithMany(u => u.LunchFlowAccounts).HasForeignKey(e => e.UserID);

        builder
            .HasOne(e => e.LinkedAccount)
            .WithOne(a => a.LunchFlowAccount)
            .HasForeignKey<LunchFlowAccount>(e => e.LinkedAccountId);

        builder.ToTable("LunchFlowAccount");
    }
}
