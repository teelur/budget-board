using BudgetBoard.Database.Models;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service.Helpers;

internal static class TransactionCategoriesHelpers
{
    /// <summary>
    /// Retrieves the parent category name for a given category.
    /// </summary>
    /// <param name="category">
    /// The name of the category whose parent is to be found.
    /// </param>
    /// <param name="customCategories">
    /// A collection of custom categories to include in the search.
    /// </param>
    /// <returns>
    /// The name of the parent category if found; otherwise, an empty string.
    /// </returns>
    internal static string GetParentCategory(
        string category,
        IEnumerable<ITransactionCategory> categories
    )
    {
        var foundCategory = categories.FirstOrDefault(c =>
            c.Value.Equals(category, StringComparison.CurrentCultureIgnoreCase)
        );

        if (foundCategory != null)
        {
            return string.IsNullOrEmpty(foundCategory.Parent)
                ? foundCategory.Value
                : foundCategory.Parent;
        }

        return string.Empty;
    }

    /// <summary>
    /// Determines whether the specified category is a parent category.
    /// A parent category is one that has at least one other category referencing it as its parent.
    /// </summary>
    /// <param name="category">The category name to check.</param>
    /// <param name="customCategories">A collection of custom categories to include in the search.</param>
    /// <returns>
    /// True if the specified category is a parent category; otherwise, false.
    /// </returns>
    internal static bool GetIsParentCategory(
        string category,
        IEnumerable<ITransactionCategory> categories
    )
    {
        if (string.IsNullOrEmpty(category))
        {
            // Empty category is Uncategorized, which should be counted as a parent.
            return true;
        }

        var foundCategory = categories.FirstOrDefault(c =>
            c.Value.Equals(category, StringComparison.CurrentCultureIgnoreCase)
        );
        if (foundCategory != null)
        {
            return string.IsNullOrEmpty(foundCategory.Parent);
        }
        return false;
    }

    /// <summary>
    /// Retrieves the category and subcategory (if any) for a given category.
    /// </summary>
    /// <param name="category">
    /// The name of the category whose parent is to be found.
    /// </param>
    /// <param name="allCategories">
    /// A collection of categories to include in the search.
    /// </param>
    /// <returns>
    /// A tuple with the parent and child categories. Child may be empty.
    /// </returns>
    internal static (string parent, string child) GetFullCategory(
        string category,
        IEnumerable<ITransactionCategory> categories
    )
    {
        var parentCategory = GetParentCategory(category, categories);
        var childCategory = GetIsParentCategory(category, categories) ? string.Empty : category;
        return (parentCategory, childCategory);
    }

    /// <summary>
    /// Combines built-in and custom transaction categories based on the specified settings.
    /// The emojis the user has assigned to their categories are applied to the result.
    /// </summary>
    /// <param name="customCategories">
    /// A collection of custom transaction categories to include in the combined list.
    /// </param>
    /// <param name="disableBuiltInTransactionCategories">
    /// A flag indicating whether to exclude built-in transaction categories.
    /// </param>
    /// <returns>
    /// A read-only list containing all applicable categories.
    /// </returns>
    internal static IReadOnlyList<ITransactionCategoryResponse> GetAllTransactionCategories(
        ApplicationUser userData
    )
    {
        var allTransactionCategories = new List<CategoryResponse>();
        allTransactionCategories.AddRange(
            userData.TransactionCategories.Select(tc => new CategoryResponse(tc)).ToList()
        );

        // Special categories are always included, regardless of user settings.
        // A user's own "Goals" category, made while built-in categories were off, replaces ours.
        var hasOwnGoalsCategory = userData.TransactionCategories.Any(c =>
            c.Value.Equals(
                TransactionCategoriesConstants.GoalsCategory,
                StringComparison.OrdinalIgnoreCase
            )
        );
        allTransactionCategories.AddRange(
            TransactionCategoriesConstants
                .SpecialTransactionCategories.Where(tc =>
                    !hasOwnGoalsCategory
                    || tc.Value != TransactionCategoriesConstants.GoalsCategory
                )
                .Select(tc => new CategoryResponse(tc))
                .ToList()
        );

        if (userData.UserSettings?.DisableBuiltInTransactionCategories != true)
        {
            allTransactionCategories.AddRange(
                TransactionCategoriesConstants
                    .DefaultTransactionCategories.Select(tc => new CategoryResponse(tc))
                    .ToList()
            );
        }

        // Icons are stored separately, so that built-in categories can have one too.
        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var icon in userData.TransactionCategoryIcons)
        {
            icons[icon.Category] = icon.Icon;
        }

        foreach (var category in allTransactionCategories)
        {
            category.Icon = icons.GetValueOrDefault(category.Value, string.Empty);
        }

        return allTransactionCategories;
    }
}
