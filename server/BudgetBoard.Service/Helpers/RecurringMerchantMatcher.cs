using System.Text;

namespace BudgetBoard.Service.Helpers;

internal enum RecurringMerchantMatch
{
    None,

    /// <summary>
    /// The names overlap, but not enough to be sure.
    /// </summary>
    Similar,

    /// <summary>
    /// The names are identical but say nothing specific, such as "Check 1234".
    /// </summary>
    Generic,

    /// <summary>
    /// Every distinctive word in the expected name appears in the transaction's name.
    /// </summary>
    Same,
}

/// <summary>
/// Compares merchant names while ignoring the reference numbers and filler banks add to them.
/// </summary>
internal static class RecurringMerchantMatcher
{
    private const int MinimumSimilarWordLength = 3;

    private static readonly HashSet<string> FillerWords =
    [
        "ACH",
        "AUTOPAY",
        "BILL",
        "BILLPAY",
        "CARD",
        "CASH",
        "CHECK",
        "CHECKCARD",
        "CHEQUE",
        "CO",
        "COM",
        "CORP",
        "CREDIT",
        "DEBIT",
        "DEPOSIT",
        "EFT",
        "FROM",
        "HTTP",
        "HTTPS",
        "INC",
        "LLC",
        "LTD",
        "MASTERCARD",
        "ONLINE",
        "PAYMENT",
        "PAYPAL",
        "PMT",
        "POS",
        "PURCHASE",
        "RECURRING",
        "SQ",
        "THE",
        "TO",
        "TRANSFER",
        "TST",
        "VENMO",
        "VISA",
        "WEB",
        "WITHDRAWAL",
        "WWW",
        "ZELLE",
    ];

    /// <summary>
    /// Compares an expected merchant name with a transaction's merchant name.
    /// </summary>
    /// <param name="expected">The name to look for.</param>
    /// <param name="actual">The transaction's merchant name.</param>
    /// <param name="specificity">The share of the transaction's words covered by the expected name.</param>
    public static RecurringMerchantMatch Compare(
        string? expected,
        string? actual,
        out double specificity
    )
    {
        specificity = 0;
        var expectedWords = GetWords(expected);
        var actualWords = GetWords(actual);

        if (expectedWords.Count == 0 || actualWords.Count == 0)
        {
            var expectedText = Compact(expected);
            if (expectedText.Length == 0 || expectedText != Compact(actual))
            {
                return RecurringMerchantMatch.None;
            }

            specificity = 1;
            return RecurringMerchantMatch.Generic;
        }

        if (string.Concat(expectedWords) == string.Concat(actualWords))
        {
            specificity = 1;
            return RecurringMerchantMatch.Same;
        }

        var sharedWords = expectedWords.Distinct().Intersect(actualWords).ToList();
        specificity = (double)sharedWords.Count / actualWords.Distinct().Count();
        if (sharedWords.Count == expectedWords.Distinct().Count())
        {
            return RecurringMerchantMatch.Same;
        }

        var firstWord = expectedWords[0];
        var shorterCount = Math.Min(
            expectedWords.Distinct().Count(),
            actualWords.Distinct().Count()
        );
        return
            firstWord.Length >= MinimumSimilarWordLength
            && firstWord == actualWords[0]
            && sharedWords.Count * 2 >= shorterCount
            ? RecurringMerchantMatch.Similar
            : RecurringMerchantMatch.None;
    }

    private static List<string> GetWords(string? name)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var character in (name ?? string.Empty).ToUpperInvariant())
        {
            // Apostrophes are dropped so that "McDonald's" and "McDonalds" agree.
            if (character is '\'' or '’')
            {
                continue;
            }
            if (char.IsLetterOrDigit(character))
            {
                word.Append(character);
                continue;
            }

            AddWord();
        }
        AddWord();
        return words;

        void AddWord()
        {
            var text = word.ToString();
            word.Clear();
            if (text.Length > 0 && !text.Any(char.IsDigit) && !FillerWords.Contains(text))
            {
                words.Add(text);
            }
        }
    }

    private static string Compact(string? name) =>
        new([.. (name ?? string.Empty).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant)]);
}
