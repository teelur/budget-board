namespace BudgetBoard.Database.Models;

public static class SupportedLanguages
{
    public const string SystemDefault = "default";
    private const string EnglishUnitedStates = "en-us";
    private const string German = "de";
    private const string French = "fr";
    private const string BrazilianPortuguese = "pt-br";
    private const string ChineseSimplified = "zh-hans";
    private const string Indonesian = "id";
    private const string Italian = "it";
    private const string Russian = "ru";

    public static IReadOnlyList<string> SupportedCultureNames { get; } =
    [
        EnglishUnitedStates,
        German,
        French,
        BrazilianPortuguese,
        ChineseSimplified,
        Indonesian,
        Italian,
        Russian,
    ];

    public static IReadOnlyList<string> AllUserLanguageOptions { get; } =
    [SystemDefault, .. SupportedCultureNames];
}
