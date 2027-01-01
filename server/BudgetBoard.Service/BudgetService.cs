using System.ComponentModel.DataAnnotations;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public class BudgetService(
    ILogger<IBudgetService> logger,
    UserDataContext userDataContext,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IBudgetService
{
    /// <inheritdoc />
    public async Task CreateBudgetsAsync(
        Guid userGuid,
        IEnumerable<IBudgetCreateRequest> requests,
        bool autoManageParents = false
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        int newBudgetsCount = 0;
        List<string> errors = [];
        foreach (var request in requests)
        {
            var error = TryAddBudget(userData, request, allCategories, out var newBudget);
            if (error != null)
            {
                errors.Add(error);
                continue;
            }
            newBudgetsCount++;

            if (
                autoManageParents
                && !TransactionCategoriesHelpers.GetIsParentCategory(
                    request.Category,
                    allCategories
                )
            )
            {
                var parentCategory = TransactionCategoriesHelpers.GetParentCategory(
                    request.Category,
                    allCategories
                );

                var parentBudgetAlreadyExists = userData.Budgets.Any(b =>
                    b.Month.Month == request.Month.Month
                    && b.Month.Year == request.Month.Year
                    && b.Category.Equals(
                        parentCategory,
                        StringComparison.InvariantCultureIgnoreCase
                    )
                );

                if (parentBudgetAlreadyExists)
                {
                    UpdateParentBudgetLimit(parentCategory, newBudget!, userData);
                    continue;
                }

                var parentBudgetRequest = new BudgetCreateRequest
                {
                    Month = request.Month,
                    Category = parentCategory,
                    Limit = GetBudgetChildrenLimit(parentCategory, request.Month, userData),
                };

                error = TryAddBudget(
                    userData,
                    parentBudgetRequest,
                    allCategories,
                    out var newParentBudget
                );
                if (error != null)
                {
                    errors.Add(error);
                    continue;
                }
                newParentBudget!.AutoUpdateLimit = GetAutoUpdateLimitForCreatedParent(
                    userData,
                    parentCategory,
                    request.Month
                );
                newBudgetsCount++;
            }
        }

        BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);

        await userDataContext.SaveChangesAsync();
        if (errors.Count > 0)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["BudgetCreateCompletedWithErrorsLog", newBudgetsCount, errors.Count]
            );
            throw new BudgetBoardServiceException(
                responseLocalizer["BudgetCreateCompletedWithErrorsError", string.Join('\n', errors)]
            );
        }
        else
        {
            logger.LogInformation(
                "{LogMessage}",
                logLocalizer["BudgetCreateCompletedLog", newBudgetsCount]
            );
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IBudgetResponse>> ReadBudgetsAsync(
        Guid userGuid,
        DateOnly month
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);

        var budgets = userData
            .Budgets.Where(b => b.Month.Month == month.Month && b.Month.Year == month.Year)
            .ToList();

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        var rolloverBudgets = budgets.Where(b => b.RolloverStartMonth.HasValue).ToList();

        if (rolloverBudgets.Count == 0)
        {
            return budgets.Select(b => new BudgetResponse(b)).ToList();
        }

        var budgetsByCategoryMonth = userData
            .Budgets.GroupBy(b => GetCategoryMonthKey(b.Category, b.Month))
            .ToDictionary(g => g.Key, g => g.First());

        // Rollover can only accumulate from months that have budgets, starting no earlier than the
        // earliest start month, and only from months before the one being read.
        var earliestBudgetMonth = userData.Budgets.Min(b => b.Month);
        var earliestStartMonth = rolloverBudgets.Min(b => b.RolloverStartMonth!.Value);
        var spendFrom = StartOfMonth(
            earliestStartMonth > earliestBudgetMonth ? earliestStartMonth : earliestBudgetMonth
        );
        var spendTo = StartOfMonth(month).AddMonths(-1);
        var categorySpendMap =
            spendFrom <= spendTo
                ? await BuildCategorySpendMapAsync(userData.Id, spendFrom, spendTo)
                : [];

        var rollovers = rolloverBudgets.ToDictionary(
            b => b.ID,
            b =>
                CalculateRollover(
                    b,
                    earliestBudgetMonth,
                    budgetsByCategoryMonth,
                    categorySpendMap,
                    allCategories
                )
        );

        // Rollover is on for either a parent or its children, never both. A parent without its own
        // rollover shows the sum of its children's.
        return budgets
            .Select(b =>
            {
                if (
                    b.RolloverStartMonth.HasValue
                    || !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
                )
                {
                    return new BudgetResponse(b, rollovers.GetValueOrDefault(b.ID));
                }

                var childrenRollover = rolloverBudgets
                    .Where(child =>
                        TransactionCategoriesHelpers
                            .GetParentCategory(child.Category, allCategories)
                            .Equals(b.Category, StringComparison.InvariantCultureIgnoreCase)
                    )
                    .Sum(child => rollovers[child.ID]);

                return new BudgetResponse(b, childrenRollover);
            })
            .ToList();
    }

    /// <inheritdoc />
    public async Task UpdateBudgetAsync(Guid userGuid, IBudgetUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var budget = GetBudgetById(userData, request.ID);

        budget.Limit = request.Limit;

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var isParent = TransactionCategoriesHelpers.GetIsParentCategory(
            budget.Category,
            allCategories
        );

        var rolloverStartMonth = NormalizeToMonth(request.RolloverStartMonth);
        if (rolloverStartMonth != budget.RolloverStartMonth)
        {
            if (
                rolloverStartMonth.HasValue
                && HasRolloverConflict(userData, budget.Category, budget.Month, allCategories)
            )
            {
                logger.LogError("{LogMessage}", logLocalizer["BudgetRolloverConflictLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["BudgetRolloverConflictError"]
                );
            }

            // Rollover is a standing setting for the category, so it carries forward to later months.
            var budgetMonth = NormalizeToMonth(budget.Month);
            foreach (
                var categoryBudget in userData.Budgets.Where(b =>
                    b.Category.Equals(budget.Category, StringComparison.InvariantCultureIgnoreCase)
                    && NormalizeToMonth(b.Month) >= budgetMonth
                )
            )
            {
                categoryBudget.RolloverStartMonth = rolloverStartMonth;
            }
        }

        if (isParent && request.AutoUpdateLimit.HasValue)
        {
            budget.AutoUpdateLimit = request.AutoUpdateLimit.Value;
        }
        BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);

        // If the budget being updated is a parent category, ensure that the sum of its children does not exceed the new limit.
        if (isParent)
        {
            var childBudgetsLimitTotal = GetBudgetChildrenLimit(
                budget.Category,
                budget.Month,
                userData
            );

            if (BudgetHasChildren(userData, budget) && childBudgetsLimitTotal > budget.Limit)
            {
                logger.LogError("{LogMessage}", logLocalizer["BudgetUpdateParentLimitErrorLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["BudgetUpdateParentLimitError"]
                );
            }
        }
        // If the budget being updated is a child category, ensure that the sum of its siblings does not exceed the limit of the parent.
        else
        {
            var parentCategory = TransactionCategoriesHelpers.GetParentCategory(
                budget.Category,
                allCategories
            );

            if (string.IsNullOrWhiteSpace(parentCategory))
            {
                await userDataContext.SaveChangesAsync();
                return;
            }

            var parentBudget = userData.Budgets.SingleOrDefault(b =>
                b.Category.Equals(parentCategory, StringComparison.CurrentCultureIgnoreCase)
                && b.Month.Month == budget.Month.Month
                && b.Month.Year == budget.Month.Year
            );

            var childBudgetsLimitTotal = GetBudgetChildrenLimit(
                parentCategory,
                budget.Month,
                userData
            );

            if (parentBudget != null)
            {
                if (childBudgetsLimitTotal > parentBudget.Limit)
                {
                    parentBudget.Limit = childBudgetsLimitTotal;
                }
            }
            else
            {
                // Any new budgets shouldn't run into this case, but for pre v2.2.0 budgets,
                // we should create a parent budget if it doesn't exist
                var newParentBudget = new Budget
                {
                    Month = budget.Month,
                    Category = parentCategory,
                    Limit = childBudgetsLimitTotal,
                    AutoUpdateLimit = GetAutoUpdateLimitForCreatedParent(
                        userData,
                        parentCategory,
                        budget.Month
                    ),
                    UserID = userData.Id,
                };
                userDataContext.Budgets.Add(newParentBudget);
            }
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task DeleteBudgetAsync(Guid userGuid, Guid budgetGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var budget = GetBudgetById(userData, budgetGuid);

        userDataContext.Budgets.Remove(budget);

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        if (TransactionCategoriesHelpers.GetIsParentCategory(budget.Category, allCategories))
        {
            var childBudgetsForMonth = GetChildBudgetsForMonth(
                userData,
                budget.Category,
                budget.Month
            );

            foreach (var childBudget in childBudgetsForMonth)
            {
                userDataContext.Budgets.Remove(childBudget);
            }
        }
        else
        {
            userData.Budgets.Remove(budget);
            BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<BudgetTemplateExport> ExportBudgetAsync(Guid userGuid, DateOnly month)
    {
        var userData = await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            userGuid,
            users =>
                users
                    .Include(u => u.Budgets)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.TransactionCategoryIcons)
                    .Include(u => u.UserSettings)
        );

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

        var export = new BudgetTemplateExport
        {
            Version = 1,
            Name = $"{month:MMMM yyyy} Budget",
            ExportedAt = DateTime.UtcNow,
            Categories = [],
        };

        var parentCategories = allCategories
            .Where(c => TransactionCategoriesHelpers.GetIsParentCategory(c.Value, allCategories))
            .ToList();

        foreach (var parent in parentCategories)
        {
            var parentKey = parent.Value.ToLowerInvariant();
            var hasParentBudget = budgetsByCategory.TryGetValue(parentKey, out var parentBudget);

            var children = allCategories
                .Where(c =>
                    !TransactionCategoriesHelpers.GetIsParentCategory(c.Value, allCategories)
                    && TransactionCategoriesHelpers
                        .GetParentCategory(c.Value, allCategories)
                        .Equals(parent.Value, StringComparison.InvariantCultureIgnoreCase)
                )
                .ToList();

            var childItems = new List<BudgetTemplateCategoryItem>();
            foreach (var child in children)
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

            if (hasParentBudget || childItems.Count > 0)
            {
                export.Categories.Add(
                    new BudgetTemplateCategoryItem
                    {
                        Name = parent.Value,
                        CategoryType = parent.CategoryType,
                        Limit = parentBudget?.Limit ?? childItems.Sum(c => c.Limit),
                        RolloverEnabled = parentBudget?.RolloverStartMonth.HasValue ?? false,
                        Icon = iconsByCategory.GetValueOrDefault(parentKey, parent.Icon),
                        Subcategories = childItems,
                    }
                );
            }
        }

        var processedCategoryKeys = export
            .Categories.SelectMany(p =>
                new[] { p.Name.ToLowerInvariant() }.Concat(
                    p.Subcategories.Select(c => c.Name.ToLowerInvariant())
                )
            )
            .ToHashSet();

        foreach (var budget in monthBudgets)
        {
            var key = budget.Category.ToLowerInvariant();
            if (!processedCategoryKeys.Contains(key))
            {
                var cat = allCategories.FirstOrDefault(c =>
                    c.Value.Equals(budget.Category, StringComparison.InvariantCultureIgnoreCase)
                );
                export.Categories.Add(
                    new BudgetTemplateCategoryItem
                    {
                        Name = budget.Category,
                        CategoryType = cat?.CategoryType ?? TransactionCategoryTypes.Expense,
                        Limit = budget.Limit,
                        RolloverEnabled = budget.RolloverStartMonth.HasValue,
                        Icon = iconsByCategory.GetValueOrDefault(key, cat?.Icon ?? string.Empty),
                        Subcategories = [],
                    }
                );
            }
        }

        return export;
    }

    /// <inheritdoc />
    public async Task ImportBudgetAsync(Guid userGuid, BudgetImportRequest request)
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

        var userData = await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            userGuid,
            users =>
                users
                    .Include(u => u.Budgets)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.TransactionCategoryIcons)
                    .Include(u => u.UserSettings)
        );

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var targetMonth = StartOfMonth(request.Month);

        var availableCategoryNames = allCategories
            .Select(c => c.Value)
            .Concat(
                request.NewCategories?
                    .Where(c => !string.IsNullOrWhiteSpace(c.Name))
                    .Select(c => c.Name.Trim()) ?? []
            )
            .ToHashSet(StringComparer.InvariantCultureIgnoreCase);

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

        void ApplyCategoryIcon(string categoryName, string? icon)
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
                var newIcon = new CategoryIcon
                {
                    Category = categoryName,
                    Icon = iconValue,
                    UserID = userData.Id,
                };
                userDataContext.TransactionCategoryIcons.Add(newIcon);
                if (!userData.TransactionCategoryIcons.Contains(newIcon))
                {
                    userData.TransactionCategoryIcons.Add(newIcon);
                }
            }
        }

        // 1. Create any requested new categories that don't exist yet
        if (request.NewCategories != null && request.NewCategories.Count > 0)
        {
            var orderedNewCategories = request
                .NewCategories.OrderBy(c => string.IsNullOrWhiteSpace(c.Parent) ? 0 : 1)
                .ToList();

            foreach (var newCat in orderedNewCategories)
            {
                if (string.IsNullOrWhiteSpace(newCat.Name))
                {
                    continue;
                }

                var trimmedName = newCat.Name.Trim();
                var exists = allCategories.Any(c =>
                    c.Value.Equals(trimmedName, StringComparison.InvariantCultureIgnoreCase)
                );
                if (!exists)
                {
                    var parentName = newCat.Parent?.Trim() ?? string.Empty;
                    if (parentName.Equals(trimmedName, StringComparison.InvariantCultureIgnoreCase))
                    {
                        parentName = string.Empty;
                    }

                    string resolvedType;
                    if (!string.IsNullOrEmpty(parentName))
                    {
                        var parentCategory = allCategories.FirstOrDefault(c =>
                            c.Value.Equals(parentName, StringComparison.OrdinalIgnoreCase)
                        );
                        if (parentCategory == null)
                        {
                            logger.LogError(
                                "{LogMessage}",
                                logLocalizer["TransactionCategoryParentNotFoundLog"]
                            );
                            throw new BudgetBoardServiceException(
                                responseLocalizer["TransactionCategoryParentNotFoundError"]
                            );
                        }
                        if (
                            !TransactionCategoriesHelpers.GetIsParentCategory(
                                parentName,
                                allCategories
                            )
                        )
                        {
                            logger.LogError(
                                "{LogMessage}",
                                logLocalizer["TransactionCategoryParentNotFoundLog"]
                            );
                            throw new BudgetBoardServiceException(
                                responseLocalizer["TransactionCategoryParentNotFoundError"]
                            );
                        }

                        resolvedType = parentCategory.CategoryType;
                    }
                    else
                    {
                        resolvedType = string.Equals(
                            newCat.CategoryType,
                            TransactionCategoryTypes.Income,
                            StringComparison.InvariantCultureIgnoreCase
                        )
                            ? TransactionCategoryTypes.Income
                            : TransactionCategoryTypes.Expense;
                    }

                    var category = new Category
                    {
                        Value = trimmedName,
                        Parent = parentName,
                        CategoryType = resolvedType,
                        UserID = userData.Id,
                    };
                    userDataContext.TransactionCategories.Add(category);
                    if (!userData.TransactionCategories.Contains(category))
                    {
                        userData.TransactionCategories.Add(category);
                    }

                    if (!string.IsNullOrWhiteSpace(newCat.Icon))
                    {
                        ApplyCategoryIcon(category.Value, newCat.Icon);
                    }

                    allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
                }
            }

            await userDataContext.SaveChangesAsync();
            allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        }

        // 2. Process budget items
        var existingBudgetsForMonth = userData
            .Budgets.Where(b =>
                b.Month.Month == targetMonth.Month && b.Month.Year == targetMonth.Year
            )
            .ToDictionary(b => b.Category.ToLowerInvariant(), b => b);

        foreach (var item in request.Items)
        {
            var categoryName = item.Category.Trim();
            var categoryKey = categoryName.ToLowerInvariant();

            if (!string.IsNullOrWhiteSpace(item.Icon))
            {
                ApplyCategoryIcon(categoryName, item.Icon);
            }

            DateOnly? resolvedRolloverStartMonth = null;
            if (item.RolloverEnabled)
            {
                if (!HasRolloverConflict(userData, categoryName, targetMonth, allCategories))
                {
                    var inheritedStart = GetInheritedRolloverStartMonth(
                        userData,
                        categoryName,
                        targetMonth
                    );
                    resolvedRolloverStartMonth = inheritedStart ?? targetMonth;
                }
            }

            var limit = Math.Max(0, item.Limit);

            if (existingBudgetsForMonth.TryGetValue(categoryKey, out var existingBudget))
            {
                if (request.OverwriteExisting)
                {
                    existingBudget.Limit = limit;
                    foreach (
                        var categoryBudget in userData.Budgets.Where(b =>
                            b.Category.Equals(
                                categoryName,
                                StringComparison.InvariantCultureIgnoreCase
                            )
                            && NormalizeToMonth(b.Month) >= targetMonth
                        )
                    )
                    {
                        categoryBudget.RolloverStartMonth = resolvedRolloverStartMonth;
                    }
                }
            }
            else
            {
                var newBudget = new Budget
                {
                    Month = targetMonth,
                    Category = categoryName,
                    Limit = limit,
                    RolloverStartMonth = resolvedRolloverStartMonth,
                    AutoUpdateLimit = GetInheritedAutoUpdateLimit(
                        userData,
                        categoryName,
                        targetMonth
                    ),
                    UserID = userData.Id,
                };
                userDataContext.Budgets.Add(newBudget);
                if (!userData.Budgets.Contains(newBudget))
                {
                    userData.Budgets.Add(newBudget);
                }
                existingBudgetsForMonth[categoryKey] = newBudget;
                if (request.OverwriteExisting)
                {
                    foreach (
                        var categoryBudget in userData.Budgets.Where(b =>
                            !ReferenceEquals(b, newBudget)
                            && b.Category.Equals(
                                categoryName,
                                StringComparison.InvariantCultureIgnoreCase
                            )
                            && NormalizeToMonth(b.Month) >= targetMonth
                        )
                    )
                    {
                        categoryBudget.RolloverStartMonth = resolvedRolloverStartMonth;
                    }
                }
            }
        }

        // 3. Ensure parent limits are at least the sum of their children
        foreach (
            var parent in allCategories.Where(c =>
                TransactionCategoriesHelpers.GetIsParentCategory(c.Value, allCategories)
            )
        )
        {
            var parentBudget = userData.Budgets.FirstOrDefault(b =>
                b.Category.Equals(parent.Value, StringComparison.InvariantCultureIgnoreCase)
                && b.Month.Month == targetMonth.Month
                && b.Month.Year == targetMonth.Year
            );

            var childTotal = GetBudgetChildrenLimit(parent.Value, targetMonth, userData);

            if (parentBudget != null)
            {
                if (request.OverwriteExisting && childTotal > parentBudget.Limit)
                {
                    parentBudget.Limit = childTotal;
                }
            }
            else if (childTotal > 0)
            {
                var newParentBudget = new Budget
                {
                    Month = targetMonth,
                    Category = parent.Value,
                    Limit = childTotal,
                    AutoUpdateLimit = GetAutoUpdateLimitForCreatedParent(
                        userData,
                        parent.Value,
                        targetMonth
                    ),
                    UserID = userData.Id,
                };
                userDataContext.Budgets.Add(newParentBudget);
                if (!userData.Budgets.Contains(newParentBudget))
                {
                    userData.Budgets.Add(newParentBudget);
                }
            }
        }

        BudgetHelpers.SyncAutoUpdatedLimits(userData, allCategories);

        await userDataContext.SaveChangesAsync();
    }


    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id)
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
                    .Include(u => u.UserSettings)
        );
    }

    private Budget GetBudgetById(ApplicationUser userData, Guid budgetGuid)
    {
        var budget = userData.Budgets.SingleOrDefault(b => b.ID == budgetGuid);
        if (budget == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["BudgetNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["BudgetNotFoundError"]);
        }

        return budget;
    }

    private string? TryAddBudget(
        ApplicationUser userData,
        IBudgetCreateRequest request,
        IEnumerable<ITransactionCategoryResponse> allCategories,
        out Budget? newBudget
    )
    {
        newBudget = null;
        if (
            allCategories.All(c =>
                !c.Value.Equals(request.Category, StringComparison.InvariantCultureIgnoreCase)
            )
        )
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["BudgetCreateCategoryNotFoundLog", request.Category]
            );
            return responseLocalizer["BudgetCreateCategoryNotFoundError", request.Category];
        }

        var budgetForCategoryAlreadyExists = userData.Budgets.Any(b =>
            b.Month.Month == request.Month.Month
            && b.Month.Year == request.Month.Year
            && b.Category.Equals(request.Category, StringComparison.InvariantCultureIgnoreCase)
        );

        if (budgetForCategoryAlreadyExists)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "BudgetCreateDuplicateLog",
                    request.Category,
                    request.Month.ToString("yyyy-MM")
                ]
            );
            return responseLocalizer[
                "BudgetCreateDuplicateError",
                request.Category,
                request.Month.ToString("yyyy-MM")
            ];
        }

        newBudget = new Budget
        {
            Month = request.Month,
            Category = request.Category,
            Limit = request.Limit,
            // Rollover can't be on for both a parent and its children, so it's dropped on conflict.
            RolloverStartMonth = HasRolloverConflict(
                userData,
                request.Category,
                request.Month,
                allCategories
            )
                ? null
                : NormalizeToMonth(request.RolloverStartMonth)
                    ?? GetInheritedRolloverStartMonth(userData, request.Category, request.Month),
            AutoUpdateLimit = GetInheritedAutoUpdateLimit(
                userData,
                request.Category,
                request.Month
            ),
            UserID = userData.Id,
        };

        userDataContext.Budgets.Add(newBudget);
        return null;
    }

    private static List<Budget> GetChildBudgetsForMonth(
        ApplicationUser userData,
        string parentCategory,
        DateOnly monthDate
    )
    {
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var childBudgets = userData.Budgets.Where(b =>
            !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
            && TransactionCategoriesHelpers
                .GetParentCategory(b.Category, allCategories)
                .Equals(parentCategory, StringComparison.CurrentCultureIgnoreCase)
        );

        List<Budget> childBudgetsForMonth =
        [
            .. childBudgets
                .Where(b => b.Month.Month == monthDate.Month && b.Month.Year == monthDate.Year)
                .DistinctBy(b => b.Category.ToLowerInvariant()),
        ];

        return childBudgetsForMonth;
    }

    private static bool BudgetHasChildren(ApplicationUser userData, Budget budget) =>
        GetChildBudgetsForMonth(userData, budget.Category, budget.Month).Count > 0;

    private static decimal GetBudgetChildrenLimit(
        string parentCategory,
        DateOnly date,
        ApplicationUser userData
    ) => GetChildBudgetsForMonth(userData, parentCategory, date).Sum(b => b.Limit);

    private static (string Category, int Year, int Month) GetCategoryMonthKey(
        string category,
        DateOnly month
    ) => (category.ToLowerInvariant(), month.Year, month.Month);

    private static DateOnly? NormalizeToMonth(DateOnly? date) =>
        date.HasValue ? StartOfMonth(date.Value) : null;

    private static DateOnly StartOfMonth(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>
    /// Rollover can be on for a parent category or for its children, but not both, because the
    /// parent's spending already includes its children's and the balance would be counted twice.
    /// Checks the budget's month and every later month, since rollover settings carry forward.
    /// </summary>
    private static bool HasRolloverConflict(
        ApplicationUser userData,
        string category,
        DateOnly month,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        var fromMonth = StartOfMonth(month);
        var isParent = TransactionCategoriesHelpers.GetIsParentCategory(category, allCategories);
        var parentCategory = TransactionCategoriesHelpers.GetParentCategory(
            category,
            allCategories
        );

        return userData.Budgets.Any(b =>
            b.RolloverStartMonth.HasValue
            && StartOfMonth(b.Month) >= fromMonth
            && (
                isParent
                    ? !TransactionCategoriesHelpers.GetIsParentCategory(b.Category, allCategories)
                        && TransactionCategoriesHelpers
                            .GetParentCategory(b.Category, allCategories)
                            .Equals(category, StringComparison.InvariantCultureIgnoreCase)
                    : b.Category.Equals(parentCategory, StringComparison.InvariantCultureIgnoreCase)
            )
        );
    }

    /// <summary>
    /// A new budget keeps the rollover setting of the most recent earlier budget for its category,
    /// so enabling rollover once applies to every month after it until it is disabled.
    /// </summary>
    private static DateOnly? GetInheritedRolloverStartMonth(
        ApplicationUser userData,
        string category,
        DateOnly month
    ) => GetMostRecentEarlierBudget(userData, category, month)?.RolloverStartMonth;

    /// <summary>
    /// A new budget keeps the auto-update setting of the most recent earlier budget for its category.
    /// </summary>
    private static bool GetInheritedAutoUpdateLimit(
        ApplicationUser userData,
        string category,
        DateOnly month
    ) => GetMostRecentEarlierBudget(userData, category, month)?.AutoUpdateLimit ?? false;

    /// <summary>
    /// A parent budget created on the user's behalf from its subcategories was never given a limit of
    /// its own, so it follows them unless an earlier budget for the category says otherwise.
    /// </summary>
    private static bool GetAutoUpdateLimitForCreatedParent(
        ApplicationUser userData,
        string parentCategory,
        DateOnly month
    ) => GetMostRecentEarlierBudget(userData, parentCategory, month)?.AutoUpdateLimit ?? true;

    private static Budget? GetMostRecentEarlierBudget(
        ApplicationUser userData,
        string category,
        DateOnly month
    ) =>
        userData
            .Budgets.Where(b =>
                b.Category.Equals(category, StringComparison.InvariantCultureIgnoreCase)
                && NormalizeToMonth(b.Month) < NormalizeToMonth(month)
            )
            .OrderByDescending(b => b.Month)
            .FirstOrDefault();

    /// <summary>
    /// Totals transaction amounts per category and month, mirroring how the budgets page
    /// attributes spending: a transaction counts toward both its category and its subcategory.
    /// Hidden accounts, deleted transactions and the hide-from-budgets category are excluded.
    /// </summary>
    private async Task<Dictionary<(string, int, int), decimal>> BuildCategorySpendMapAsync(
        Guid userId,
        DateOnly fromMonth,
        DateOnly toMonth
    )
    {
        var start = new DateOnly(fromMonth.Year, fromMonth.Month, 1);
        var end = new DateOnly(toMonth.Year, toMonth.Month, 1).AddMonths(1).AddDays(-1);

        var transactions = await userDataContext
            .Transactions.Where(t =>
                t.Account!.UserID == userId
                && t.Account.HideTransactions == false
                && t.Deleted == null
                && t.Category != TransactionCategoriesConstants.HideFromBudgetsCategory
                && t.Date >= start
                && t.Date <= end
            )
            .Select(t => new
            {
                t.Category,
                t.Subcategory,
                t.Date,
                t.Amount,
            })
            .ToListAsync();

        var spendMap = new Dictionary<(string, int, int), decimal>();

        foreach (var transaction in transactions)
        {
            var category = transaction.Category ?? string.Empty;
            AddSpend(spendMap, category, transaction.Date, transaction.Amount);

            var subcategory = transaction.Subcategory;
            if (
                !string.IsNullOrEmpty(subcategory)
                && !subcategory.Equals(category, StringComparison.InvariantCultureIgnoreCase)
            )
            {
                AddSpend(spendMap, subcategory, transaction.Date, transaction.Amount);
            }
        }

        return spendMap;
    }

    private static void AddSpend(
        Dictionary<(string, int, int), decimal> spendMap,
        string category,
        DateOnly date,
        decimal amount
    )
    {
        var key = GetCategoryMonthKey(category, date);
        spendMap[key] = spendMap.GetValueOrDefault(key) + amount;
    }

    /// <summary>
    /// Sums the unspent remainder of every month from the budget's rollover start month up to
    /// (but excluding) its own month. Overspent months contribute a negative amount, so a deficit
    /// carries forward until it is paid back. Months with no budget for the category are skipped,
    /// so spending in an unbudgeted month does not count against the balance.
    /// </summary>
    private static decimal CalculateRollover(
        Budget budget,
        DateOnly earliestBudgetMonth,
        IReadOnlyDictionary<(string, int, int), Budget> budgetsByCategoryMonth,
        IReadOnlyDictionary<(string, int, int), decimal> categorySpendMap,
        IEnumerable<ITransactionCategoryResponse> allCategories
    )
    {
        if (budget.RolloverStartMonth is not DateOnly startMonth)
        {
            return 0;
        }

        // Expense amounts are stored negative, so they need flipping to count against a limit.
        var sign = IsIncomeCategory(budget.Category, allCategories) ? 1 : -1;

        // Nothing exists before the first budget, so starting earlier just adds empty months.
        var effectiveStart = startMonth > earliestBudgetMonth ? startMonth : earliestBudgetMonth;
        var month = new DateOnly(effectiveStart.Year, effectiveStart.Month, 1);

        var rollover = 0m;

        while (month < budget.Month)
        {
            var key = GetCategoryMonthKey(budget.Category, month);
            if (budgetsByCategoryMonth.TryGetValue(key, out var priorBudget))
            {
                rollover += priorBudget.Limit - (categorySpendMap.GetValueOrDefault(key) * sign);
            }

            month = month.AddMonths(1);
        }

        return rollover;
    }

    private static bool IsIncomeCategory(
        string category,
        IEnumerable<ITransactionCategoryResponse> allCategories
    ) =>
        allCategories
            .FirstOrDefault(c =>
                c.Value.Equals(category, StringComparison.InvariantCultureIgnoreCase)
            )
            ?.CategoryType.Equals(
                TransactionCategoryTypes.Income,
                StringComparison.InvariantCultureIgnoreCase
            ) ?? false;

    private static void UpdateParentBudgetLimit(
        string parentCategory,
        Budget childBudget,
        ApplicationUser userData
    )
    {
        var parentBudget = userData.Budgets.Single(b =>
            b.Category.Equals(parentCategory, StringComparison.CurrentCultureIgnoreCase)
            && b.Month.Month == childBudget.Month.Month
            && b.Month.Year == childBudget.Month.Year
        );

        // A parent budget cannot have a limit less than the sum of its children.
        if (parentBudget.Limit < parentBudget.Limit + childBudget.Limit)
        {
            parentBudget.Limit += childBudget.Limit;
        }
    }
}
