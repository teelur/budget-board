namespace BudgetBoard.Database.Models;

/// <summary>
/// The text that the database and the API use for each member of an enum.
/// Unlike <see cref="Enum.TryParse{TEnum}(string?, out TEnum)"/>, parsing only accepts that exact
/// text, so numbers and other casings are rejected.
/// </summary>
public static class EnumText<TEnum>
    where TEnum : struct, Enum
{
    private static readonly Dictionary<TEnum, string> _texts = Enum.GetValues<TEnum>()
        .ToDictionary(
            value => value,
            value =>
                typeof(TEnum).IsDefined(typeof(LowercaseTextAttribute), false)
                    ? value.ToString().ToLowerInvariant()
                    : value.ToString()
        );

    private static readonly Dictionary<string, TEnum> _values = _texts.ToDictionary(
        pair => pair.Value,
        pair => pair.Key,
        StringComparer.Ordinal
    );

    public static IReadOnlyCollection<string> All => _texts.Values;

    public static string From(TEnum value) => _texts[value];

    public static TEnum Parse(string text) => _values[text];

    public static bool TryParse(string? text, out TEnum value)
    {
        value = default;
        return text is not null && _values.TryGetValue(text, out value);
    }
}
