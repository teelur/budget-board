using BudgetBoard.Database.Models;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BudgetBoard.Database.Data;

/// <summary>
/// Stores an enum as its <see cref="EnumText{TEnum}"/> text.
/// </summary>
internal sealed class EnumTextConverter<TEnum>()
    : ValueConverter<TEnum, string>(
        value => EnumText<TEnum>.From(value),
        text => EnumText<TEnum>.Parse(text)
    )
    where TEnum : struct, Enum;
