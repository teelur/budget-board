using System.Globalization;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Models;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public partial class SimpleFinService
{
    private async Task<List<string>> RefreshSimpleFinAccountsAsync(
        ApplicationUser userData,
        IEnumerable<ISimpleFinAccountData> simpleFinAccounts
    )
    {
        List<string> errors = [];

        foreach (var simpleFinAccount in simpleFinAccounts)
        {
            try
            {
                var organization = await UpsertOrganizationAsync(userData, simpleFinAccount.Org);
                if (organization == null)
                {
                    logger.LogError(
                        "{LogMessage}",
                        logLocalizer[
                            "SyncSimpleFinOrganizationCreationErrorLog",
                            simpleFinAccount.Name
                        ]
                    );
                    errors.Add(
                        responseLocalizer[
                            "SyncSimpleFinOrganizationCreationError",
                            simpleFinAccount.Name
                        ]
                    );
                    continue;
                }

                await UpsertAccountAsync(userData, simpleFinAccount, organization.ID);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "{LogMessage}",
                    logLocalizer[
                        "SimpleFinAccountSyncExceptionLog",
                        simpleFinAccount.Name,
                        ex.Message
                    ]
                );
                errors.Add(
                    responseLocalizer["SimpleFinAccountSyncException", simpleFinAccount.Name]
                );
            }
        }

        return errors;
    }

    /// <returns>The user's organization, or null if it could not be created.</returns>
    private async Task<SimpleFinOrganization?> UpsertOrganizationAsync(
        ApplicationUser userData,
        ISimpleFinOrganizationData organization
    )
    {
        var existingOrganization = userData.SimpleFinOrganizations.SingleOrDefault(o =>
            o.Domain == organization.Domain
        );
        if (existingOrganization == null)
        {
            await simpleFinOrganizationService.CreateSimpleFinOrganizationAsync(
                userData.Id,
                new SimpleFinOrganizationCreateRequest
                {
                    Domain = organization.Domain,
                    SimpleFinUrl = organization.SimpleFinUrl,
                    Name = organization.Name,
                    Url = organization.Url,
                    SyncID = organization.SyncID,
                }
            );

            return userData.SimpleFinOrganizations.SingleOrDefault(o =>
                o.Domain == organization.Domain
            );
        }

        await simpleFinOrganizationService.UpdateSimpleFinOrganizationAsync(
            userData.Id,
            new SimpleFinOrganizationUpdateRequest
            {
                ID = existingOrganization.ID,
                Domain = organization.Domain,
                SimpleFinUrl = organization.SimpleFinUrl,
                Name = organization.Name,
                Url = organization.Url,
            }
        );
        return existingOrganization;
    }

    private async Task UpsertAccountAsync(
        ApplicationUser userData,
        ISimpleFinAccountData simpleFinAccount,
        Guid organizationId
    )
    {
        var existingAccount = userData.SimpleFinAccounts.SingleOrDefault(a =>
            a.SyncID == simpleFinAccount.Id && a.Organization?.Domain == simpleFinAccount.Org.Domain
        );
        if (existingAccount == null)
        {
            await simpleFinAccountService.CreateSimpleFinAccountAsync(
                userData.Id,
                new SimpleFinAccountCreateRequest
                {
                    SyncID = simpleFinAccount.Id,
                    Name = simpleFinAccount.Name,
                    Currency = simpleFinAccount.Currency,
                    Balance = decimal.Parse(simpleFinAccount.Balance, CultureInfo.InvariantCulture),
                    BalanceDate = simpleFinAccount.BalanceDate,
                    OrganizationId = organizationId,
                }
            );
        }
        else
        {
            await simpleFinAccountService.UpdateSimpleFinAccountAsync(
                userData.Id,
                new SimpleFinAccountUpdateRequest
                {
                    ID = existingAccount.ID,
                    SyncID = simpleFinAccount.Id,
                    Name = simpleFinAccount.Name,
                    Currency = simpleFinAccount.Currency,
                    Balance = decimal.Parse(simpleFinAccount.Balance, CultureInfo.InvariantCulture),
                    BalanceDate = DateTimeOffset
                        .FromUnixTimeSeconds(simpleFinAccount.BalanceDate)
                        .UtcDateTime,
                    LastSync = existingAccount.LastSync,
                }
            );
        }
    }

    private async Task<List<string>> SyncAccountsAsync(
        ApplicationUser userData,
        IEnumerable<ISimpleFinAccountData> accountsData
    )
    {
        List<string> errors = [];
        foreach (var accountData in accountsData)
        {
            var simpleFinAccount = userData.SimpleFinAccounts.FirstOrDefault(a =>
                a.SyncID == accountData.Id
            );
            if (simpleFinAccount == null)
            {
                logger.LogError(
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountNotFoundForSyncLog", accountData.Name]
                );
                errors.Add(
                    responseLocalizer["SimpleFinAccountNotFoundForSyncError", accountData.Name]
                );

                continue;
            }

            var linkedAccount = userData.Accounts.FirstOrDefault(a =>
                a.ID == simpleFinAccount.LinkedAccountId
            );
            if (linkedAccount == null)
            {
                logger.LogInformation(
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountNotLinkedLog", accountData.Name]
                );
                continue;
            }

            // Deleted accounts do not get updated during sync.
            if (linkedAccount.Deleted.HasValue)
            {
                logger.LogInformation(
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountDeletedSkipLog", linkedAccount.Name]
                );
                continue;
            }

            try
            {
                var transactionErrors = await SyncTransactionsAsync(
                    userData,
                    simpleFinAccount,
                    accountData.Transactions
                );
                errors.AddRange(transactionErrors);

                var balanceSyncErrors = await SyncBalancesAsync(
                    userData,
                    simpleFinAccount.ID,
                    accountData
                );
                errors.AddRange(balanceSyncErrors);

                if (transactionErrors.Count == 0 && balanceSyncErrors.Count == 0)
                {
                    simpleFinAccount.LastSync = nowProvider.UtcNow;
                }
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "{LogMessage}",
                    logLocalizer["SimpleFinAccountSyncExceptionLog", accountData.Name, ex.Message]
                );
                errors.Add(responseLocalizer["SimpleFinAccountSyncException", accountData.Name]);
            }
        }

        return errors;
    }

    private async Task<List<string>> SyncTransactionsAsync(
        ApplicationUser userData,
        SimpleFinAccount simpleFinAccount,
        IEnumerable<ISimpleFinTransactionData> transactionsData
    )
    {
        List<string> errors = [];
        if (!transactionsData.Any())
            return errors;

        var userAccount = userData.Accounts.FirstOrDefault(a =>
            a.SimpleFinAccount != null && a.SimpleFinAccount.ID == simpleFinAccount.ID
        );
        if (userAccount == null)
        {
            logger.LogError(
                "{LogMessage}",
                logLocalizer["SimpleFinAccountNotFoundForTransactionLog", simpleFinAccount.ID]
            );
            errors.Add(
                responseLocalizer[
                    "SimpleFinAccountNotFoundForTransactionError",
                    simpleFinAccount.ID
                ]
            );
            return errors;
        }

        // Updated as transactions are created, since a response can repeat one.
        var syncedIds = userAccount.Transactions.Select(t => t.SyncID ?? string.Empty).ToHashSet();

        // SyncStartDate allows the user to specify a date from which to start syncing transactions.
        // If it is unset, all transactions will be synced.
        var transactionsToSync = transactionsData.Where(t =>
            !simpleFinAccount.SyncStartDate.HasValue
            || DateOnly.FromDateTime(
                DateTime.UnixEpoch.AddSeconds(t.Pending ? t.TransactedAt : t.Posted)
            ) >= simpleFinAccount.SyncStartDate.Value
        );

        foreach (var transactionData in transactionsToSync)
        {
            if (syncedIds.Contains(transactionData.Id))
            {
                // Transaction already exists.
                continue;
            }

            var newTransaction = new TransactionCreateRequest
            {
                SyncID = transactionData.Id,
                Amount = decimal.Parse(transactionData.Amount, CultureInfo.InvariantCulture),
                Date = DateOnly.FromDateTime(
                    transactionData.Pending
                        ? DateTime.UnixEpoch.AddSeconds(transactionData.TransactedAt)
                        : DateTime.UnixEpoch.AddSeconds(transactionData.Posted)
                ),
                MerchantName = transactionData.Description,
                Source = EnumText<TransactionSource>.From(TransactionSource.SimpleFIN),
                AccountID = userAccount.ID,
            };

            await transactionService.CreateTransactionAsync(userData, newTransaction);

            if (!string.IsNullOrEmpty(transactionData.Id))
            {
                syncedIds.Add(transactionData.Id);
            }
        }

        return errors;
    }

    private async Task<List<string>> SyncBalancesAsync(
        ApplicationUser userData,
        Guid simpleFinAccountId,
        ISimpleFinAccountData accountData
    )
    {
        List<string> errors = [];
        var error = await SyncHelpers.SyncBalance(
            userData,
            new BalanceCreateRequest
            {
                AccountID = userData
                    .Accounts.First(a =>
                        a.SimpleFinAccount != null && a.SimpleFinAccount.ID == simpleFinAccountId
                    )
                    .ID,
                Amount = decimal.Parse(accountData.Balance, CultureInfo.InvariantCulture),
                Date = DateOnly.FromDateTime(
                    DateTime.UnixEpoch.AddSeconds(accountData.BalanceDate)
                ),
            },
            balanceService
        );
        if (error.HasValue)
        {
            errors.Add(responseLocalizer[error.Value.ErrorKey, [.. error.Value.ErrorParams]]);
        }

        return errors;
    }
}
