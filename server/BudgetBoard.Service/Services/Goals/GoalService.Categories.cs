using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;

namespace BudgetBoard.Service;

public partial class GoalService
{
    /// <summary>
    /// The category that tracks a goal, as a child of the "Goals" category. Its name is checked
    /// here, and the caller saves it.
    /// </summary>
    private static Category BuildGoalCategory(ApplicationUser userData, string name) =>
        new()
        {
            Value = GetAvailableCategoryValue(
                name,
                TransactionCategoriesHelpers.GetAllTransactionCategories(userData),
                null
            ),
            Parent = GetGoalsParent(userData),
            CategoryType = TransactionCategoryTypes.Expense,
            UserID = userData.Id,
        };

    /// <summary>
    /// The parent for goal categories: "Goals". Empty when a user's own "Goals" category is a
    /// subcategory, since categories only nest one level, or an income category, since its type
    /// would be inherited.
    /// </summary>
    private static string GetGoalsParent(ApplicationUser userData)
    {
        var goalsCategory = TransactionCategoriesHelpers
            .GetAllTransactionCategories(userData)
            .First(c =>
                c.Value.Equals(
                    TransactionCategoriesConstants.GoalsCategory,
                    StringComparison.OrdinalIgnoreCase
                )
            );

        return
            string.IsNullOrEmpty(goalsCategory.Parent)
            && goalsCategory.CategoryType == TransactionCategoryTypes.Expense
            ? goalsCategory.Value
            : string.Empty;
    }

    private async Task RenameGoalCategoryAsync(ApplicationUser userData, Goal goal)
    {
        var category = goal.Category!;
        var value = GetAvailableCategoryValue(
            goal.Name.Trim(),
            TransactionCategoriesHelpers.GetAllTransactionCategories(userData),
            category.ID
        );
        if (value.Equals(category.Value, StringComparison.Ordinal))
        {
            return;
        }

        await transactionCategoryService.UpdateTransactionCategoryAsync(
            userData.Id,
            new TransactionCategoryUpdateRequest
            {
                ID = category.ID,
                Value = value,
                Parent = category.Parent,
                CategoryType = category.CategoryType,
            }
        );
    }

    /// <summary>
    /// Whether a category still has the name it was given for a goal with this name.
    /// </summary>
    private static bool IsAutomaticCategoryValue(string value, string goalName)
    {
        var name = goalName.Trim();
        var suffixedName = $"{name} Goal";
        if (
            value.Equals(name, StringComparison.OrdinalIgnoreCase)
            || value.Equals(suffixedName, StringComparison.OrdinalIgnoreCase)
        )
        {
            return true;
        }

        return value.StartsWith($"{suffixedName} ", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(value[(suffixedName.Length + 1)..], out var number)
            && number >= 2;
    }

    /// <summary>
    /// Category names must be unique, so a goal named like an existing category (for example
    /// "Travel") gets a " Goal" suffix, then a number.
    /// </summary>
    private static string GetAvailableCategoryValue(
        string name,
        IEnumerable<ITransactionCategoryResponse> allCategories,
        Guid? ownCategoryId
    )
    {
        bool IsTaken(string value) =>
            value.Equals(
                TransactionCategoriesConstants.GoalsCategory,
                StringComparison.OrdinalIgnoreCase
            )
            || allCategories.Any(c =>
                c.ID != ownCategoryId && c.Value.Equals(value, StringComparison.OrdinalIgnoreCase)
            );

        if (!IsTaken(name))
        {
            return name;
        }

        var candidate = $"{name} Goal";
        for (var suffix = 2; IsTaken(candidate); suffix++)
        {
            candidate = $"{name} Goal {suffix}";
        }

        return candidate;
    }
}
