using System.ComponentModel.DataAnnotations;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class BudgetService
{
    /// <inheritdoc />
    public async Task<BudgetTemplateExport> ExportBudgetAsync(Guid userGuid, DateOnly month)
    {
        var userData = await GetCurrentUserWithIconsAsync(userGuid);

        var monthBudgets = userData
            .Budgets.Where(b => b.Month.Month == month.Month && b.Month.Year == month.Year)
            .ToList();

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var iconsByCategory = userData
            .TransactionCategoryIcons.GroupBy(i => i.Category.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.First().Icon);
        var budgetsByCategory = monthBudgets
            .GroupBy(b => b.Category.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => g.First());

        var categories = allCategories
            .Where(c => TransactionCategoriesHelpers.GetIsParentCategory(c.Value, allCategories))
            .Select(parent =>
                BuildParentTemplateItem(parent, allCategories, budgetsByCategory, iconsByCategory)
            )
            .OfType<BudgetTemplateCategoryItem>()
            .ToList();

        categories.AddRange(
            BuildUnlistedTemplateItems(categories, monthBudgets, allCategories, iconsByCategory)
        );

        return new BudgetTemplateExport
        {
            Version = 1,
            Name = $"{month:MMMM yyyy} Budget",
            ExportedAt = DateTime.UtcNow,
            Categories = categories,
        };
    }

    /// <summary>
    /// Returns null when neither the parent nor any of its children has a budget.
    /// </summary>
    private static BudgetTemplateCategoryItem? BuildParentTemplateItem(
        ITransactionCategoryResponse parent,
        IEnumerable<ITransactionCategoryResponse> allCategories,
        IReadOnlyDictionary<string, Budget> budgetsByCategory,
        IReadOnlyDictionary<string, string> iconsByCategory
    )
    {
        var childItems = new List<BudgetTemplateCategoryItem>();
        foreach (
            var child in allCategories.Where(c =>
                !TransactionCategoriesHelpers.GetIsParentCategory(c.Value, allCategories)
                && TransactionCategoriesHelpers
                    .GetParentCategory(c.Value, allCategories)
                    .Equals(parent.Value, StringComparison.OrdinalIgnoreCase)
            )
        )
        {
            var childKey = child.Value.ToLowerInvariant();
            if (budgetsByCategory.TryGetValue(childKey, out var childBudget))
            {
                childItems.Add(
                    new BudgetTemplateCategoryItem
                    {
                        Name = child.Value,
                        CategoryType = child.CategoryType,
                        Limit = childBudget.Limit,
                        RolloverEnabled = childBudget.RolloverStartMonth.HasValue,
                        Icon = iconsByCategory.GetValueOrDefault(childKey, child.Icon),
                        Subcategories = [],
                    }
                );
            }
        }

        var parentKey = parent.Value.ToLowerInvariant();
        var hasParentBudget = budgetsByCategory.TryGetValue(parentKey, out var parentBudget);
        if (!hasParentBudget && childItems.Count == 0)
        {
            return null;
        }

        return new BudgetTemplateCategoryItem
        {
            Name = parent.Value,
            CategoryType = parent.CategoryType,
            Limit = parentBudget?.Limit ?? childItems.Sum(c => c.Limit),
            RolloverEnabled = parentBudget?.RolloverStartMonth.HasValue ?? false,
            Icon = iconsByCategory.GetValueOrDefault(parentKey, parent.Icon),
            Subcategories = childItems,
        };
    }

    /// <summary>
    /// Budgets whose category did not appear in the category tree are exported at the top level.
    /// </summary>
    private static List<BudgetTemplateCategoryItem> BuildUnlistedTemplateItems(
        IEnumerable<BudgetTemplateCategoryItem> listedItems,
        IEnumerable<Budget> monthBudgets,
        IEnumerable<ITransactionCategoryResponse> allCategories,
        IReadOnlyDictionary<string, string> iconsByCategory
    )
    {
        var listedKeys = listedItems
            .SelectMany(p =>
                new[] { p.Name.ToLowerInvariant() }.Concat(
                    p.Subcategories.Select(c => c.Name.ToLowerInvariant())
                )
            )
            .ToHashSet();

        var unlistedItems = new List<BudgetTemplateCategoryItem>();
        foreach (var budget in monthBudgets)
        {
            var key = budget.Category.ToLowerInvariant();
            if (listedKeys.Contains(key))
            {
                continue;
            }

            var category = allCategories.FirstOrDefault(c =>
                c.Value.Equals(budget.Category, StringComparison.OrdinalIgnoreCase)
            );
            unlistedItems.Add(
                new BudgetTemplateCategoryItem
                {
                    Name = budget.Category,
                    CategoryType = category?.CategoryType ?? TransactionCategoryTypes.Expense,
                    Limit = budget.Limit,
                    RolloverEnabled = budget.RolloverStartMonth.HasValue,
                    Icon = iconsByCategory.GetValueOrDefault(key, category?.Icon ?? string.Empty),
                    Subcategories = [],
                }
            );
        }

        return unlistedItems;
    }

    /// <inheritdoc />
    public async Task ImportBudgetAsync(Guid userGuid, BudgetImportRequest request)
    {
        ValidateImportRequest(request);

        var userData = await GetCurrentUserWithIconsAsync(userGuid);
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var targetMonth = StartOfMonth(request.Month);

        EnsureImportCategoriesExist(request, allCategories);

        if (request.NewCategories != null && request.NewCategories.Count > 0)
        {
            AddImportedCategories(userData, request.NewCategories);
            await userDataContext.SaveChangesAsync();
            allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        }

        ImportBudgetItems(userData, request, targetMonth, allCategories);
        CoverImportedChildrenWithParents(
            userData,
            targetMonth,
            request.OverwriteExisting,
            allCategories
        );
        BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);

        await userDataContext.SaveChangesAsync();
    }

    private static void ValidateImportRequest(BudgetImportRequest request)
    {
        var validationResults = new List<ValidationResult>();
        if (
            !Validator.TryValidateObject(
                request,
                new ValidationContext(request),
                validationResults,
                validateAllProperties: true
            )
        )
        {
            throw new BudgetBoardServiceException(validationResults[0].ErrorMessage);
        }
    }

    /// <summary>
    /// Every item must name a category that exists or is about to be created. This is checked up
    /// front so that a bad item cannot leave a partial import behind.
    /// </summary>
    private void EnsureImportCategoriesExist(
        BudgetImportRequest request,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var availableCategoryNames = allCategories
            .Select(c => c.Value)
            .Concat(
                request
                    .NewCategories?.Where(c => !string.IsNullOrWhiteSpace(c.Name))
                    .Select(c => c.Name.Trim()) ?? []
            )
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var item in request.Items)
        {
            var categoryName = item.Category?.Trim() ?? string.Empty;
            if (
                string.IsNullOrWhiteSpace(categoryName)
                || !availableCategoryNames.Contains(categoryName)
            )
            {
                logger.LogWarning(
                    "{LogMessage}",
                    logLocalizer["BudgetCreateCategoryNotFoundLog", categoryName]
                );
                throw new BudgetBoardServiceException(
                    responseLocalizer["BudgetCreateCategoryNotFoundError", categoryName]
                );
            }
        }
    }

    private void AddImportedCategories(
        ApplicationUser userData,
        IEnumerable<BudgetImportCategoryCreateRequest> newCategories
    )
    {
        foreach (
            var newCategory in newCategories.OrderBy(c =>
                string.IsNullOrWhiteSpace(c.Parent) ? 0 : 1
            )
        )
        {
            if (string.IsNullOrWhiteSpace(newCategory.Name))
            {
                continue;
            }

            var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
            var name = newCategory.Name.Trim();
            if (allCategories.Any(c => c.Value.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var parentName = newCategory.Parent?.Trim() ?? string.Empty;
            if (parentName.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                parentName = string.Empty;
            }

            userDataContext.TransactionCategories.Add(
                new Category
                {
                    Value = name,
                    Parent = parentName,
                    CategoryType = ResolveImportedCategoryType(
                        parentName,
                        newCategory.CategoryType,
                        allCategories
                    ),
                    UserID = userData.Id,
                }
            );
            ApplyCategoryIcon(userData, name, newCategory.Icon);
        }
    }

    /// <summary>
    /// A subcategory takes its parent's type. A parent category is an expense unless it says income.
    /// </summary>
    private string ResolveImportedCategoryType(
        string parentName,
        string requestedType,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        if (string.IsNullOrEmpty(parentName))
        {
            return string.Equals(
                requestedType,
                TransactionCategoryTypes.Income,
                StringComparison.OrdinalIgnoreCase
            )
                ? TransactionCategoryTypes.Income
                : TransactionCategoryTypes.Expense;
        }

        var parentCategory = allCategories.FirstOrDefault(c =>
            c.Value.Equals(parentName, StringComparison.OrdinalIgnoreCase)
        );
        if (
            parentCategory == null
            || !TransactionCategoriesHelpers.GetIsParentCategory(parentName, allCategories)
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryParentNotFoundLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryParentNotFoundError"]
            );
        }

        return parentCategory.CategoryType;
    }

    private void ApplyCategoryIcon(ApplicationUser userData, string categoryName, string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon))
        {
            return;
        }

        var iconValue = icon.Trim();
        if (iconValue.Length > CategoryIcon.MaxIconLength)
        {
            iconValue = iconValue[..CategoryIcon.MaxIconLength];
        }

        var existingIcon = userData.TransactionCategoryIcons.FirstOrDefault(i =>
            i.Category.Equals(categoryName, StringComparison.OrdinalIgnoreCase)
        );

        if (existingIcon != null)
        {
            existingIcon.Icon = iconValue;
        }
        else
        {
            userDataContext.TransactionCategoryIcons.Add(
                new CategoryIcon
                {
                    Category = categoryName,
                    Icon = iconValue,
                    UserID = userData.Id,
                }
            );
        }
    }

    private void ImportBudgetItems(
        ApplicationUser userData,
        BudgetImportRequest request,
        DateOnly targetMonth,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var existingBudgetsForMonth = userData
            .Budgets.Where(b =>
                b.Month.Month == targetMonth.Month && b.Month.Year == targetMonth.Year
            )
            .ToDictionary(b => b.Category.ToLowerInvariant(), b => b);

        foreach (var item in request.Items)
        {
            var categoryName = item.Category.Trim();
            var categoryKey = categoryName.ToLowerInvariant();

            ApplyCategoryIcon(userData, categoryName, item.Icon);

            DateOnly? rolloverStartMonth =
                item.RolloverEnabled
                && !HasRolloverConflict(userData, categoryName, targetMonth, allCategories)
                    ? GetInheritedRolloverStartMonth(userData, categoryName, targetMonth)
                        ?? targetMonth
                    : null;
            var limit = Math.Max(0, item.Limit);

            if (existingBudgetsForMonth.TryGetValue(categoryKey, out var existingBudget))
            {
                if (!request.OverwriteExisting)
                {
                    continue;
                }

                existingBudget.Limit = limit;
            }
            else
            {
                var newBudget = new Budget
                {
                    Month = targetMonth,
                    Category = categoryName,
                    Limit = limit,
                    RolloverStartMonth = rolloverStartMonth,
                    AutoUpdateLimit = GetInheritedAutoUpdateLimit(
                        userData,
                        categoryName,
                        targetMonth
                    ),
                    UserID = userData.Id,
                };
                userDataContext.Budgets.Add(newBudget);
                existingBudgetsForMonth[categoryKey] = newBudget;
            }

            if (request.OverwriteExisting)
            {
                SetRolloverFromMonth(userData, categoryName, targetMonth, rolloverStartMonth);
            }
        }
    }

    /// <summary>
    /// A parent limit must be at least the sum of its children's. An existing limit is only raised
    /// when the import is allowed to overwrite.
    /// </summary>
    private void CoverImportedChildrenWithParents(
        ApplicationUser userData,
        DateOnly targetMonth,
        bool overwriteExisting,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        foreach (
            var parent in allCategories.Where(c =>
                TransactionCategoriesHelpers.GetIsParentCategory(c.Value, allCategories)
            )
        )
        {
            var parentBudget = userData.Budgets.FirstOrDefault(b =>
                b.Category.Equals(parent.Value, StringComparison.OrdinalIgnoreCase)
                && b.Month.Month == targetMonth.Month
                && b.Month.Year == targetMonth.Year
            );
            var childTotal = GetBudgetChildrenLimit(parent.Value, targetMonth, userData);

            if (parentBudget == null)
            {
                if (childTotal > 0)
                {
                    AddParentBudget(userData, parent.Value, targetMonth, childTotal);
                }
            }
            else if (overwriteExisting && childTotal > parentBudget.Limit)
            {
                parentBudget.Limit = childTotal;
            }
        }
    }

    private async Task<ApplicationUser> GetCurrentUserWithIconsAsync(Guid id)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
                users
                    .Include(u => u.Budgets)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.TransactionCategoryIcons)
                    .Include(u => u.UserSettings)
        );
    }
}
