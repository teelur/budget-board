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

public class AccountTypeService(
    ILogger<IAccountTypeService> logger,
    UserDataContext userDataContext,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IAccountTypeService
{
    /// <inheritdoc />
    public async Task CreateAccountTypeAsync(Guid userGuid, IAccountTypeCreateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var allAccountTypes = GetAllAccountTypes(userData);

        ValidateAccountTypeData(
            request.Value,
            request.Parent,
            request.Classification,
            allAccountTypes
        );

        var newAccountType = new AccountType
        {
            Value = request.Value,
            Parent = request.Parent,
            Classification = EnumText<AccountTypeClassification>.Parse(
                ResolveClassification(request.Parent, request.Classification, allAccountTypes)
            ),
            UserID = userData.Id,
        };

        userDataContext.AccountTypes.Add(newAccountType);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IAccountTypeResponse>> ReadAccountTypesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return GetAllAccountTypes(userData);
    }

    /// <inheritdoc />
    public async Task UpdateAccountTypeAsync(Guid userGuid, IAccountTypeUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var accountType = GetAccountTypeById(userData, request.ID);
        var allAccountTypes = GetAllAccountTypes(userData);

        ValidateAccountTypeData(
            request.Value ?? accountType.Value,
            request.Parent ?? accountType.Parent,
            request.Classification
                ?? EnumText<AccountTypeClassification>.From(accountType.Classification),
            allAccountTypes.Where(a => a.ID != request.ID)
        );

        var oldValue = accountType.Value;

        if (
            request.Value != null
            && !request.Value.Equals(oldValue, StringComparison.OrdinalIgnoreCase)
        )
        {
            accountType.Value = request.Value;
            UpdateAccountsUsingType(userData.Accounts, oldValue, request.Value);
            UpdateChildrenParentValue(userData.AccountTypes, oldValue, request.Value);
        }
        if (
            request.Parent != null
            && !request.Parent.Equals(accountType.Parent, StringComparison.OrdinalIgnoreCase)
        )
        {
            var oldParent = accountType.Parent;
            accountType.Parent = request.Parent;
            if (
                string.IsNullOrEmpty(oldParent)
                && !request.Parent.Equals(oldParent, StringComparison.OrdinalIgnoreCase)
            )
            {
                UpdateOrphanedChildren(userData.AccountTypes, oldValue);
            }
        }
        if (
            request.Classification != null
            && !request.Classification.Equals(
                EnumText<AccountTypeClassification>.From(accountType.Classification),
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            accountType.Classification = EnumText<AccountTypeClassification>.Parse(
                ResolveClassification(
                    request.Parent ?? accountType.Parent,
                    request.Classification,
                    allAccountTypes
                )
            );
            UpdateChildrenClassification(
                userData.AccountTypes,
                oldValue,
                accountType.Classification
            );
        }

        await userDataContext.SaveChangesAsync();

        static void UpdateOrphanedChildren(
            ICollection<AccountType> accountTypes,
            string oldParentValue
        )
        {
            foreach (
                var child in accountTypes.Where(a =>
                    a.Parent.Equals(oldParentValue, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                child.Parent = string.Empty;
            }
        }

        static void UpdateChildrenClassification(
            ICollection<AccountType> accountTypes,
            string parentValue,
            AccountTypeClassification newClassification
        )
        {
            foreach (
                var child in accountTypes.Where(a =>
                    a.Parent.Equals(parentValue, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                child.Classification = newClassification;
            }
        }

        static void UpdateChildrenParentValue(
            ICollection<AccountType> accountTypes,
            string oldParentValue,
            string newParentValue
        )
        {
            foreach (
                var child in accountTypes.Where(a =>
                    a.Parent.Equals(oldParentValue, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                child.Parent = newParentValue;
            }
        }
    }

    /// <inheritdoc />
    public async Task ClearBuiltInAccountTypeReferencesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        foreach (var accountType in AccountTypeConstants.DefaultAccountTypes)
        {
            UpdateAccountsUsingType(userData.Accounts, accountType.Value, string.Empty);

            foreach (var customAccountType in userData.AccountTypes)
            {
                if (
                    customAccountType.Parent.Equals(
                        accountType.Value,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    customAccountType.Parent = string.Empty;
                }
            }
        }
    }

    /// <inheritdoc />
    public async Task DeleteAccountTypeAsync(Guid userGuid, Guid guid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var accountType = GetAccountTypeById(userData, guid);

        RemoveChildrenUsingType(accountType.Value);
        UpdateAccountsUsingType(userData.Accounts, accountType.Value, string.Empty);

        userData.AccountTypes.Remove(accountType);
        await userDataContext.SaveChangesAsync();

        void RemoveChildrenUsingType(string parentValue)
        {
            var children = userData
                .AccountTypes.Where(a =>
                    a.Parent.Equals(parentValue, StringComparison.OrdinalIgnoreCase)
                )
                .ToList();
            foreach (var child in children)
            {
                UpdateAccountsUsingType(userData.Accounts, child.Value, string.Empty);
                userData.AccountTypes.Remove(child);
            }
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
                    .Include(u => u.AccountTypes)
                    .Include(u => u.Accounts)
                    .Include(u => u.UserSettings)
        );
    }

    private static List<IAccountTypeResponse> GetAllAccountTypes(ApplicationUser userData)
    {
        var allAccountTypes = new List<IAccountTypeResponse>();
        allAccountTypes.AddRange(
            userData.AccountTypes.Select(at => new AccountTypeResponse(at)).ToList()
        );

        if (userData.UserSettings?.DisableBuiltInAccountTypes != true)
        {
            allAccountTypes.AddRange(
                AccountTypeConstants
                    .DefaultAccountTypes.Select(at => new AccountTypeResponse(at))
                    .ToList()
            );
        }

        return allAccountTypes;
    }

    private AccountType GetAccountTypeById(ApplicationUser userData, Guid id)
    {
        var accountType = userData.AccountTypes.FirstOrDefault(a => a.ID == id);
        if (accountType == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["AccountTypeNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["AccountTypeNotFoundError"]);
        }

        return accountType;
    }

    private void ValidateAccountTypeData(
        string value,
        string parent,
        string classification,
        IEnumerable<IAccountTypeResponse> allAccountTypes
    )
    {
        ThrowIfValueIsNullOrEmpty(value);
        ThrowIfValueAlreadyExists(value, allAccountTypes);
        ThrowIfValueSameNameAsParent(value, parent, allAccountTypes);
        ThrowIfParentNotFound(parent, allAccountTypes);
        ThrowIfInvalidClassification(classification);

        void ThrowIfValueIsNullOrEmpty(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                logger.LogError("{LogMessage}", logLocalizer["AccountTypeEmptyNameLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["AccountTypeEmptyNameError"]
                );
            }
        }

        void ThrowIfValueAlreadyExists(
            string value,
            IEnumerable<IAccountTypeResponse> allAccountTypes
        )
        {
            if (allAccountTypes.Any(a => a.Value.Equals(value, StringComparison.OrdinalIgnoreCase)))
            {
                logger.LogError("{LogMessage}", logLocalizer["AccountTypeDuplicateNameLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["AccountTypeDuplicateNameError"]
                );
            }
        }

        void ThrowIfValueSameNameAsParent(
            string value,
            string parentValue,
            IEnumerable<IAccountTypeResponse> allAccountTypes
        )
        {
            if (value.Equals(parentValue, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogError("{LogMessage}", logLocalizer["AccountTypeSameNameAsParentLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["AccountTypeSameNameAsParentError"]
                );
            }
        }

        void ThrowIfParentNotFound(
            string parentValue,
            IEnumerable<IAccountTypeResponse> allAccountTypes
        )
        {
            if (
                !string.IsNullOrEmpty(parentValue)
                && !allAccountTypes.Any(a =>
                    a.Value.Equals(parentValue, StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                logger.LogError("{LogMessage}", logLocalizer["AccountTypeParentNotFoundLog"]);
                throw new BudgetBoardServiceException(
                    responseLocalizer["AccountTypeParentNotFoundError"]
                );
            }
        }

        void ThrowIfInvalidClassification(string classification)
        {
            if (!EnumText<AccountTypeClassification>.TryParse(classification, out _))
            {
                logger.LogError(
                    "{LogMessage}",
                    logLocalizer["AccountTypeInvalidClassificationLog"]
                );
                throw new BudgetBoardServiceException(
                    responseLocalizer["AccountTypeInvalidClassificationError"]
                );
            }
        }
    }

    private static string ResolveClassification(
        string parent,
        string classification,
        IEnumerable<IAccountTypeResponse> allAccountTypes
    ) =>
        string.IsNullOrEmpty(parent)
            ? classification
            : allAccountTypes
                .First(a => a.Value.Equals(parent, StringComparison.OrdinalIgnoreCase))
                .Classification;

    private static void UpdateAccountsUsingType(
        ICollection<Account> accounts,
        string oldType,
        string newType
    )
    {
        foreach (var account in accounts)
        {
            if (string.Equals(account.Type, oldType, StringComparison.OrdinalIgnoreCase))
            {
                account.Type = newType;
            }
        }
    }
}
