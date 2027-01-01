using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BudgetBoard.Database.Data.Configurations;

internal sealed class RuleParameterBaseConfiguration : IEntityTypeConfiguration<RuleParameterBase>
{
    public void Configure(EntityTypeBuilder<RuleParameterBase> builder)
    {
        builder.ToTable("RuleParameter");

        builder
            .HasDiscriminator<string>("ParameterKind")
            .HasValue<RuleCondition>("Condition")
            .HasValue<RuleAction>("Action");
    }
}
