using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class AccountTypeConfiguration : IEntityTypeConfiguration<AccountType>
{
    public void Configure(EntityTypeBuilder<AccountType> builder)
    {
        builder.HasOne(e => e.User).WithMany(u => u.AccountTypes).HasForeignKey(e => e.UserID);

        builder
            .Property(e => e.Classification)
            .HasConversion(new EnumTextConverter<AccountTypeClassification>());
        builder.ToTable(
            "AccountType",
            table =>
                table.HasCheckConstraint(
                    "CK_AccountType_Classification_Valid",
                    $"\"Classification\" IN ('{string.Join("', '", EnumText<AccountTypeClassification>.All)}')"
                )
        );
    }
}
