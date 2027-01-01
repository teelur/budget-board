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

public class TransactionCategoryService(
    ILogger<ITransactionCategoryService> logger,
    UserDataContext userDataContext,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : ITransactionCategoryService
{
    /// <inheritdoc />
    public async Task CreateTransactionCategoryAsync(
        Guid userGuid,
        ITransactionCategoryCreateRequest request
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var allTransactionCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(
            userData
        );

        ValidateTransactionCategoryData(
            request.Value,
            request.Parent,
            request.CategoryType,
            allTransactionCategories
        );

        var newCategory = new Category
        {
            Value = request.Value,
            Parent = request.Parent,
            CategoryType = ResolveCategoryType(
                request.Parent,
                request.CategoryType,
                allTransactionCategories
            ),
            UserID = userData.Id,
        };

        userDataContext.TransactionCategories.Add(newCategory);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ITransactionCategoryResponse>> ReadTransactionCategoriesAsync(
        Guid userGuid
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
    }

    /// <inheritdoc />
    public async Task UpdateTransactionCategoryAsync(
        Guid userGuid,
        ITransactionCategoryUpdateRequest request
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var transactionCategory = GetTransactionCategoryById(userData, request.ID);
        var allTransactionCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(
            userData
        );

        ValidateTransactionCategoryData(
            request.Value,
            request.Parent,
            request.CategoryType,
            allTransactionCategories,
            request.ID
        );

        var oldValue = transactionCategory.Value;

        transactionCategory.Value = request.Value;
        transactionCategory.Parent = request.Parent;
        transactionCategory.CategoryType = ResolveCategoryType(
            request.Parent,
            request.CategoryType,
            allTransactionCategories
        );

        UpdateTransactionsUsingCategory(
            oldValue,
            request.Value,
            userData.Accounts.SelectMany(a => a.Transactions)
        );

        UpdateBudgetsUsingCategory(oldValue, request.Value, userData.Budgets);
        UpdateRuleActionsUsingCategory(
            oldValue,
            request.Value,
            userData.AutomaticRules.SelectMany(r => r.Actions)
        );
        UpdateRecurringRulesUsingCategory(oldValue, request.Value, userData.RecurringRules);
        UpdateIconsUsingCategory(oldValue, request.Value, userData.TransactionCategoryIcons);

        UpdateChildrenCategoryType(
            userData.TransactionCategories,
            oldValue,
            transactionCategory.CategoryType
        );
        UpdateChildrenParentValue(userData.TransactionCategories, oldValue, request.Value);

        BudgetHelpers.SyncAutoUpdatedLimits(
            userData,
            TransactionCategoriesHelpers.GetAllTransactionCategories(userData)
        );

        await userDataContext.SaveChangesAsync();

        static void UpdateBudgetsUsingCategory(
            string oldValue,
            string newValue,
            IEnumerable<Budget> budgets
        )
        {
            foreach (var budget in budgets)
            {
                if (budget.Category.Equals(oldValue, StringComparison.OrdinalIgnoreCase))
                    budget.Category = newValue;
            }
        }

        static void UpdateRecurringRulesUsingCategory(
            string oldValue,
            string newValue,
            IEnumerable<RecurringRule> rules
        )
        {
            foreach (var rule in rules)
            {
                if (oldValue.Equals(rule.Category, StringComparison.OrdinalIgnoreCase))
                    rule.Category = newValue;
                if (oldValue.Equals(rule.Subcategory, StringComparison.OrdinalIgnoreCase))
                    rule.Subcategory = newValue;
            }
        }

        static void UpdateChildrenCategoryType(
            ICollection<Category> categories,
            string parentValue,
            string newCategoryType
        ) =>
            categories
                .Where(c => c.Parent.Equals(parentValue, StringComparison.OrdinalIgnoreCase))
                .ToList()
                .ForEach(c => c.CategoryType = newCategoryType);

        static void UpdateChildrenParentValue(
            ICollection<Category> categories,
            string oldParentValue,
            string newParentValue
        ) =>
            categories
                .Where(c => c.Parent.Equals(oldParentValue, StringComparison.OrdinalIgnoreCase))
                .ToList()
                .ForEach(c => c.Parent = newParentValue);
    }

    /// <inheritdoc />
    public async Task SetTransactionCategoryIconAsync(
        Guid userGuid,
        ITransactionCategoryIconUpdateRequest request
    )
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var allTransactionCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(
            userData
        );

        var category = GetTransactionCategoryByValue(allTransactionCategories, request.Category);
        ThrowIfIconTooLong(request.Icon);

        ApplyIcon(
            userData.TransactionCategoryIcons.FirstOrDefault(i =>
                i.Category.Equals(category.Value, StringComparison.OrdinalIgnoreCase)
            )
        );

        try
        {
            await userDataContext.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // A concurrent request wrote this category's icon first, so the unique
            // (UserID, Category) index rejected ours. Discard the losing change,
            // then apply this request on top of the row that won.
            foreach (
                var entry in userDataContext
                    .ChangeTracker.Entries<CategoryIcon>()
                    .Where(e => e.State != EntityState.Unchanged)
                    .ToList()
            )
            {
                await entry.ReloadAsync();
            }

            ApplyIcon(
                await userDataContext.TransactionCategoryIcons.FirstOrDefaultAsync(i =>
                    i.UserID == userData.Id && i.Category == category.Value
                )
            );

            await userDataContext.SaveChangesAsync();
        }

        void ApplyIcon(CategoryIcon? existingIcon)
        {
            if (string.IsNullOrWhiteSpace(request.Icon))
            {
                if (existingIcon != null)
                    userDataContext.TransactionCategoryIcons.Remove(existingIcon);
            }
            else if (existingIcon != null)
            {
                existingIcon.Icon = request.Icon;
            }
            else
            {
                userDataContext.TransactionCategoryIcons.Add(
                    new CategoryIcon
                    {
                        Category = category.Value,
                        Icon = request.Icon,
                        UserID = userData.Id,
                    }
                );
            }
        }
    }

    /// <inheritdoc />
    public async Task ClearBuiltInTransactionCategoryReferencesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var transactions = userData.Accounts.SelectMany(a => a.Transactions);
        var builtInCategoryValues = new HashSet<string>(
            TransactionCategoriesConstants.DefaultTransactionCategories.Select(category =>
                category.Value
            ),
            StringComparer.OrdinalIgnoreCase
        );

        // Goal categories stay under "Goals", so their budgets are not counted next to the "Goals"
        // budget. A custom "Goals" category replaces the built-in one.
        if (
            userData.Goals.Any(g =>
                g.Category != null
                && g.Category.Parent.Equals(
                    TransactionCategoriesConstants.GoalsCategory,
                    StringComparison.OrdinalIgnoreCase
                )
            )
        )
        {
            builtInCategoryValues.Remove(TransactionCategoriesConstants.GoalsCategory);
            if (
                !userData.TransactionCategories.Any(c =>
                    c.Value.Equals(
                        TransactionCategoriesConstants.GoalsCategory,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
            )
            {
                userDataContext.TransactionCategories.Add(
                    new Category
                    {
                        Value = TransactionCategoriesConstants.GoalsCategory,
                        Parent = string.Empty,
                        CategoryType = TransactionCategoryTypes.Expense,
                        UserID = userData.Id,
                    }
                );
            }
        }

        // Clearing both fields would erase a goal's progress, so when its category is used under
        // another built-in category, it moves up to be the transaction's category.
        var goalCategoryValues = userData
            .Goals.Where(g => g.Category != null)
            .Select(g => g.Category!.Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var transaction in transactions)
        {
            if (
                transaction.Category != null
                && builtInCategoryValues.Contains(transaction.Category)
                && transaction.Subcategory != null
                && goalCategoryValues.Contains(transaction.Subcategory)
            )
            {
                transaction.Category = transaction.Subcategory;
                transaction.Subcategory = null;
            }
        }

        foreach (var category in builtInCategoryValues)
        {
            UpdateTransactionsUsingCategory(category, null, transactions, true);
            RemoveIconsUsingCategory(category, userData.TransactionCategoryIcons);
        }

        foreach (var category in userData.TransactionCategories)
        {
            if (builtInCategoryValues.Contains(category.Parent))
            {
                category.Parent = string.Empty;
            }
        }
    }

    /// <inheritdoc />
    public async Task RemoveCustomGoalsCategoryAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        // Only a category identical to the built-in one can be replaced by it.
        var goalsCategory = userData.TransactionCategories.FirstOrDefault(c =>
            c.Value.Equals(
                TransactionCategoriesConstants.GoalsCategory,
                StringComparison.OrdinalIgnoreCase
            )
            && string.IsNullOrEmpty(c.Parent)
            && c.CategoryType == TransactionCategoryTypes.Expense
            && userData.Goals.All(g => g.CategoryID != c.ID)
        );
        if (goalsCategory != null)
        {
            userData.TransactionCategories.Remove(goalsCategory);
        }
    }

    /// <inheritdoc />
    public async Task DeleteTransactionCategoryAsync(Guid userGuid, Guid guid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var transactionCategory = GetTransactionCategoryById(userData, guid);
        var allTransactionCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(
            userData
        );

        ThrowIfLinkedToGoal(
            userData,
            userData
                .TransactionCategories.Where(c =>
                    c.ID == transactionCategory.ID
                    || c.Parent.Equals(
                        transactionCategory.Value,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                .Select(c => c.ID)
        );

        RemoveChildrenUsingCategory(transactionCategory.Value);
        UpdateTransactionsUsingCategory(
            transactionCategory.Value,
            null,
            userData.Accounts.SelectMany(a => a.Transactions),
            true
        );
        RemoveBudgetsUsingCategory(
            transactionCategory.Value,
            userData.Budgets,
            allTransactionCategories
        );
        UpdateRuleActionsUsingCategory(
            transactionCategory.Value,
            null,
            userData.AutomaticRules.SelectMany(r => r.Actions)
        );
        RemoveIconsUsingCategory(transactionCategory.Value, userData.TransactionCategoryIcons);

        userData.TransactionCategories.Remove(transactionCategory);
        BudgetHelpers.SyncAutoUpdatedLimits(
            userData,
            TransactionCategoriesHelpers.GetAllTransactionCategories(userData)
        );
        await userDataContext.SaveChangesAsync();

        void RemoveChildrenUsingCategory(string parentValue)
        {
            var children = userData
                .TransactionCategories.Where(c =>
                    c.Parent.Equals(parentValue, StringComparison.OrdinalIgnoreCase)
                )
                .ToList();
            foreach (var child in children)
            {
                UpdateTransactionsUsingCategory(
                    child.Value,
                    null,
                    userData.Accounts.SelectMany(a => a.Transactions),
                    true
                );
                RemoveBudgetsUsingCategory(child.Value, userData.Budgets, allTransactionCategories);
                UpdateRuleActionsUsingCategory(
                    child.Value,
                    null,
                    userData.AutomaticRules.SelectMany(r => r.Actions)
                );
                RemoveIconsUsingCategory(child.Value, userData.TransactionCategoryIcons);
                userData.TransactionCategories.Remove(child);
            }
        }

        static void RemoveBudgetsUsingCategory(
            string value,
            ICollection<Budget> budgets,
            IEnumerable<ITransactionCategory> allCategories
        )
        {
            var toRemove = budgets
                .Where(b => b.Category.Equals(value, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var budget in toRemove)
                budgets.Remove(budget);
        }
    }

    /// <inheritdoc />
    public async Task DeleteTransactionCategoryIntoParentAsync(Guid userGuid, Guid guid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var transactionCategory = GetTransactionCategoryById(userData, guid);

        ThrowIfLinkedToGoal(userData, [transactionCategory.ID]);

        var value = transactionCategory.Value;
        var parent = string.IsNullOrEmpty(transactionCategory.Parent)
            ? null
            : transactionCategory.Parent;

        // Subcategories of the deleted category move up to its parent (or to the top level).
        var children = userData
            .TransactionCategories.Where(c =>
                c.Parent.Equals(value, StringComparison.OrdinalIgnoreCase)
            )
            .ToList();
        foreach (var child in children)
        {
            child.Parent = parent ?? string.Empty;
        }

        // Unlike UpdateTransactionsUsingCategory, this keeps the parent when the subcategory
        // matches, so the transaction stays in the parent category instead of becoming
        // uncategorized.
        var childValues = children.Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var transaction in userData.Accounts.SelectMany(a => a.Transactions))
        {
            (transaction.Category, transaction.Subcategory) = MoveToParent(
                transaction.Category,
                transaction.Subcategory
            );
        }

        // Recurring rules only match transactions with the same category, so they move along.
        foreach (var rule in userData.RecurringRules)
        {
            (rule.Category, rule.Subcategory) = MoveToParent(rule.Category, rule.Subcategory);
        }

        foreach (
            var budget in userData
                .Budgets.Where(b => b.Category.Equals(value, StringComparison.OrdinalIgnoreCase))
                .ToList()
        )
        {
            userData.Budgets.Remove(budget);
        }

        UpdateRuleActionsUsingCategory(
            value,
            parent,
            userData.AutomaticRules.SelectMany(r => r.Actions)
        );
        RemoveIconsUsingCategory(value, userData.TransactionCategoryIcons);

        userData.TransactionCategories.Remove(transactionCategory);
        await userDataContext.SaveChangesAsync();

        (string? Category, string? Subcategory) MoveToParent(string? category, string? subcategory)
        {
            var categoryMatches = value.Equals(category, StringComparison.OrdinalIgnoreCase);
            if (categoryMatches && childValues.Contains(subcategory ?? string.Empty))
            {
                return parent == null ? (subcategory, null) : (parent, subcategory);
            }

            return categoryMatches || value.Equals(subcategory, StringComparison.OrdinalIgnoreCase)
                ? (parent, null)
                : (category, subcategory);
        }
    }

    private void ThrowIfLinkedToGoal(ApplicationUser userData, IEnumerable<Guid> categoryIds)
    {
        var ids = categoryIds.ToHashSet();

        // Ignore goals that are already being deleted in this unit of work.
        if (
            userData.Goals.Any(g =>
                g.CategoryID.HasValue
                && ids.Contains(g.CategoryID.Value)
                && userDataContext.Entry(g).State != EntityState.Deleted
            )
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryLinkedToGoalLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryLinkedToGoalError"]
            );
        }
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
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.TransactionCategoryIcons)
                    .Include(u => u.Accounts)
                    .ThenInclude(a => a.Transactions)
                    .Include(u => u.Budgets)
                    .Include(u => u.AutomaticRules)
                    .ThenInclude(r => r.Actions)
                    .Include(u => u.RecurringRules)
                    .Include(u => u.UserSettings)
                    .Include(u => u.Goals)
        );
    }

    private Category GetTransactionCategoryById(ApplicationUser userData, Guid id)
    {
        var transactionCategory = userData.TransactionCategories.FirstOrDefault(t => t.ID == id);
        if (transactionCategory == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryNotFoundLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryNotFoundError"]
            );
        }

        return transactionCategory;
    }

    private ITransactionCategoryResponse GetTransactionCategoryByValue(
        IEnumerable<ITransactionCategoryResponse> categories,
        string value
    )
    {
        var transactionCategory = categories.FirstOrDefault(c =>
            c.Value.Equals(value, StringComparison.OrdinalIgnoreCase)
        );
        if (transactionCategory == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryNotFoundLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryNotFoundError"]
            );
        }

        return transactionCategory;
    }

    private void ValidateTransactionCategoryData(
        string value,
        string parent,
        string categoryType,
        IEnumerable<ITransactionCategoryResponse> categories,
        Guid? id = null
    )
    {
        ThrowIfDuplicateName(value, id, categories);
        ThrowIfValueIsNullOrEmpty(value);
        ThrowIfValueSameNameAsParent(value, parent);
        ThrowIfParentNotFound(parent, categories);
        ThrowIfInvalidCategoryType(categoryType);
    }

    private void ThrowIfDuplicateName(
        string value,
        Guid? id,
        IEnumerable<ITransactionCategoryResponse> categories
    )
    {
        if (
            categories.Any(c =>
            {
                var valueMatches = c.Value.Equals(value, StringComparison.OrdinalIgnoreCase);
                var idMatches = id.HasValue && c.ID == id.Value;
                return valueMatches && !idMatches;
            })
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryDuplicateNameLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryDuplicateNameError"]
            );
        }
    }

    private void ThrowIfValueIsNullOrEmpty(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryEmptyNameLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryEmptyNameError"]
            );
        }
    }

    private void ThrowIfValueSameNameAsParent(string value, string parentValue)
    {
        if (value.Equals(parentValue, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategorySameNameAsParentLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategorySameNameAsParentError"]
            );
        }
    }

    private void ThrowIfParentNotFound(
        string parentValue,
        IEnumerable<ITransactionCategory> categories
    )
    {
        if (
            !string.IsNullOrEmpty(parentValue)
            && !categories.Any(c => c.Value.Equals(parentValue, StringComparison.OrdinalIgnoreCase))
        )
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryParentNotFoundLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryParentNotFoundError"]
            );
        }
    }

    private void ThrowIfIconTooLong(string? icon)
    {
        // A null icon clears the category's icon, the same as an empty one, so it
        // must not fall through to a length check that would dereference it.
        if (icon?.Length > CategoryIcon.MaxIconLength)
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryIconTooLongLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryIconTooLongError"]
            );
        }
    }

    private void ThrowIfInvalidCategoryType(string categoryType)
    {
        if (!TransactionCategoryTypes.AllTypes.Contains(categoryType))
        {
            logger.LogError("{LogMessage}", logLocalizer["TransactionCategoryInvalidTypeLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["TransactionCategoryInvalidTypeError"]
            );
        }
    }

    private static string ResolveCategoryType(
        string parent,
        string categoryType,
        IEnumerable<ITransactionCategoryResponse> allTransactionCategories
    ) =>
        string.IsNullOrEmpty(parent)
            ? categoryType
            : allTransactionCategories
                .First(a => a.Value.Equals(parent, StringComparison.OrdinalIgnoreCase))
                .CategoryType;

    private static void UpdateTransactionsUsingCategory(
        string value,
        string? replacement,
        IEnumerable<Transaction> transactions,
        bool clearBoth = false
    )
    {
        foreach (var transaction in transactions)
        {
            var categoryMatches = (transaction.Category ?? string.Empty).Equals(
                value,
                StringComparison.OrdinalIgnoreCase
            );
            var subcategoryMatches = (transaction.Subcategory ?? string.Empty).Equals(
                value,
                StringComparison.OrdinalIgnoreCase
            );
            var eitherMatches = categoryMatches || subcategoryMatches;

            if (categoryMatches || (clearBoth && eitherMatches))
            {
                transaction.Category = replacement;
            }
            if (subcategoryMatches || (clearBoth && eitherMatches))
            {
                transaction.Subcategory = replacement;
            }
        }
    }

    private static void UpdateIconsUsingCategory(
        string oldValue,
        string newValue,
        IEnumerable<CategoryIcon> icons
    )
    {
        foreach (var icon in icons)
        {
            if (icon.Category.Equals(oldValue, StringComparison.OrdinalIgnoreCase))
                icon.Category = newValue;
        }
    }

    private static void RemoveIconsUsingCategory(string value, ICollection<CategoryIcon> icons)
    {
        var toRemove = icons
            .Where(i => i.Category.Equals(value, StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var icon in toRemove)
            icons.Remove(icon);
    }

    private static void UpdateRuleActionsUsingCategory(
        string oldValue,
        string? newValue,
        IEnumerable<RuleAction> actions
    )
    {
        foreach (var action in actions)
        {
            if (
                action.Field.Equals(
                    AutomaticRuleConstants.TransactionFields.Category,
                    StringComparison.OrdinalIgnoreCase
                ) && action.Value.Equals(oldValue, StringComparison.OrdinalIgnoreCase)
            )
                action.Value = newValue ?? string.Empty;
        }
    }
}
