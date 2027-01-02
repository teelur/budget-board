using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> builder)
    {
        builder
            .HasOne(e => e.User)
            .WithMany(u => u.Accounts)
            .HasForeignKey(e => e.UserID)
            .IsRequired();

        builder
            .HasOne(e => e.Institution)
            .WithMany(i => i.Accounts)
            .HasForeignKey(e => e.InstitutionID);

        builder.Property(e => e.Source).HasConversion(new EnumTextConverter<AccountSource>());
        builder.ToTable(
            "Account",
            table =>
                table.HasCheckConstraint(
                    "CK_Account_Source_Valid",
                    $"\"Source\" IN ('{string.Join("', '", EnumText<AccountSource>.All)}')"
                )
        );
    }
}
