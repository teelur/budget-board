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

public class AutomaticRuleService(
    ILogger<IAutomaticRuleService> logger,
    UserDataContext userDataContext,
    ITransactionService transactionService,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IAutomaticRuleService
{
    /// <inheritdoc />
    public async Task CreateAutomaticRuleAsync(Guid userGuid, IAutomaticRuleCreateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);

        if (request.Conditions.Count == 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["NoConditionsCreateLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["NoConditionsCreateError"]);
        }

        if (request.Actions.Count == 0)
        {
            logger.LogError("{LogMessage}", logLocalizer["NoActionsCreateLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["NoActionsCreateError"]);
        }

        AutomaticRuleActionValidator.Validate(request.Actions, responseLocalizer);
        ValidateConditions(request.Conditions);

        var newRuleId = Guid.NewGuid();
        var newRule = new AutomaticRule
        {
            ID = newRuleId,
            UserID = userData.Id,
            Conditions =
            [
                .. request.Conditions.Select(c => new RuleCondition
                {
                    Field = c.Field,
                    Operator = c.Operator,
                    Value = c.Value,
                    RuleID = newRuleId,
                }),
            ],
            Actions =
            [
                .. request.Actions.Select(a => new RuleAction
                {
                    Field = a.Field,
                    Operator = a.Operator,
                    Value = a.Value,
                    RuleID = newRuleId,
                }),
            ],
        };

        userDataContext.AutomaticRules.Add(newRule);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<IAutomaticRuleResponse>> ReadAutomaticRulesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        return userData.AutomaticRules.Select(r => new AutomaticRuleResponse(r)).ToList();
    }

    /// <inheritdoc />
    public async Task UpdateAutomaticRuleAsync(Guid userGuid, IAutomaticRuleUpdateRequest request)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var existingRule = GetAutomaticRuleById(userData, request.ID);

        if (request.Actions.Count > 0)
        {
            AutomaticRuleActionValidator.Validate(request.Actions, responseLocalizer);
        }

        if (request.Conditions.Count > 0)
        {
            ValidateConditions(request.Conditions);
            userDataContext.RuleConditions.RemoveRange(existingRule.Conditions);
            foreach (var condition in request.Conditions)
            {
                userDataContext.RuleConditions.Add(
                    new RuleCondition
                    {
                        Field = condition.Field,
                        Operator = condition.Operator,
                        Value = condition.Value,
                        RuleID = existingRule.ID,
                    }
                );
            }
        }
        if (request.Actions.Count > 0)
        {
            userDataContext.RuleActions.RemoveRange(existingRule.Actions);
            foreach (var action in request.Actions)
            {
                userDataContext.RuleActions.Add(
                    new RuleAction
                    {
                        Field = action.Field,
                        Operator = action.Operator,
                        Value = action.Value,
                        RuleID = existingRule.ID,
                    }
                );
            }
        }

        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task DeleteAutomaticRuleAsync(Guid userGuid, Guid ruleGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid);
        var rule = GetAutomaticRuleById(userData, ruleGuid);

        userData.AutomaticRules.Remove(rule);
        await userDataContext.SaveChangesAsync();
    }

    /// <inheritdoc />
    public async Task<string> RunOneOffAutomaticRuleAsync(
        Guid userGuid,
        IAutomaticRuleCreateRequest request
    )
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: true);
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        AutomaticRuleActionValidator.Validate(request.Actions, responseLocalizer);
        // Conditions are not pre-validated here: RunAutomaticRule compiles and validates each
        // regex as it filters (throwing before any action is applied), so a separate pass would
        // only compile the same pattern twice.

        int updatedCount = await RunAutomaticRule(userData, request, allCategories);
        logger.LogInformation("{LogMessage}", logLocalizer["RuleAppliedActionsLog", updatedCount]);

        return responseLocalizer["RuleRunSummary", updatedCount];
    }

    /// <inheritdoc />
    public async Task RunSavedAutomaticRulesAsync(Guid userGuid)
    {
        var userData = await GetCurrentUserAsync(userGuid, withTransactions: true);
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        var rules = await ReadAutomaticRulesAsync(userGuid);

        foreach (var rule in rules)
        {
            try
            {
                int updatedCount = await RunAutomaticRule(
                    userData,
                    new AutomaticRuleCreateRequest(rule),
                    allCategories
                );
                logger.LogInformation(
                    "{LogMessage}",
                    logLocalizer["RuleAppliedActionsLog", updatedCount]
                );
            }
            catch (BudgetBoardServiceException bbex)
            {
                // One saved rule that can no longer run must not block the others or the sync.
                logger.LogError(
                    bbex,
                    "{LogMessage}",
                    logLocalizer["ErrorRunningSavedRuleLog", rule.ID, bbex.Message]
                );
            }
        }
    }

    private async Task<ApplicationUser> GetCurrentUserAsync(Guid id, bool withTransactions = false)
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
            {
                var query = users
                    .Include(u => u.AutomaticRules)
                    .ThenInclude(r => r.Conditions)
                    .Include(u => u.AutomaticRules)
                    .ThenInclude(r => r.Actions)
                    .Include(u => u.TransactionCategories)
                    .Include(u => u.UserSettings);

                return withTransactions
                    ? query.Include(u => u.Accounts).ThenInclude(a => a.Transactions)
                    : query;
            }
        );
    }

    private AutomaticRule GetAutomaticRuleById(ApplicationUser userData, Guid ruleId)
    {
        var rule = userData.AutomaticRules.FirstOrDefault(r => r.ID == ruleId);
        if (rule == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["AutomaticRuleNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["AutomaticRuleNotFoundError"]);
        }
        return rule;
    }

    private async Task<int> RunAutomaticRule(
        ApplicationUser userData,
        IAutomaticRuleCreateRequest rule,
        IEnumerable<ITransactionCategory> allCategories
    )
    {
        var matchedTransactions = GetMatchingTransactions(
            rule.Conditions,
            userData.Accounts.SelectMany(a => a.Transactions),
            allCategories
        );

        logger.LogInformation(
            "{LogMessage}",
            logLocalizer["RuleMatchedTransactionsLog", matchedTransactions.Count]
        );

        return await ApplyActionsToTransactions(
            rule.Actions,
            matchedTransactions,
            allCategories,
            userData.Id
        );
    }

    /// <summary>
    /// Validates user-supplied regex conditions before they are saved or run so that a pattern
    /// which is invalid, unsupported by the non-backtracking engine, or capable of catastrophic
    /// backtracking is rejected up front rather than tying up a CPU core at match time.
    /// </summary>
    private void ValidateConditions(IEnumerable<IRuleParameterRequest> conditions)
    {
        foreach (var condition in conditions)
        {
            if (
                condition.Field.Equals(
                    AutomaticRuleConstants.TransactionFields.Merchant,
                    StringComparison.OrdinalIgnoreCase
                )
                && condition.Operator.Equals(
                    AutomaticRuleConstants.ConditionalOperators.MatchesRegex,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                AutomaticRuleConditionHandler.CreateSafeRegex(condition.Value, responseLocalizer);
            }
        }
    }

    private List<Transaction> GetMatchingTransactions(
        IEnumerable<IRuleParameterRequest> conditions,
        IEnumerable<Transaction> transactions,
        IEnumerable<ITransactionCategory> allCategories
    )
    {
        var matchedTransactions = transactions
            .NotDeleted()
            .Where(t => !t.Account!.HideTransactions);

        foreach (var condition in conditions)
        {
            try
            {
                matchedTransactions = AutomaticRuleConditionHandler.FilterOnCondition(
                    condition,
                    matchedTransactions,
                    allCategories,
                    responseLocalizer
                );
            }
            catch (BudgetBoardServiceException bbex)
            {
                logger.LogError(bbex, "{LogMessage}", logLocalizer["ErrorApplyingConditionLog"]);
                throw;
            }
        }

        return [.. matchedTransactions];
    }

    private async Task<int> ApplyActionsToTransactions(
        IEnumerable<IRuleParameterRequest> actions,
        IEnumerable<Transaction> transactions,
        IEnumerable<ITransactionCategory> allCategories,
        Guid userId
    )
    {
        int updatedCount = 0;
        foreach (var action in actions)
        {
            try
            {
                updatedCount += await AutomaticRuleActionHandler.ApplyActionToTransactions(
                    action,
                    [.. transactions],
                    allCategories,
                    transactionService,
                    userId,
                    responseLocalizer
                );
            }
            catch (BudgetBoardServiceException bbex)
            {
                logger.LogError(
                    bbex,
                    "{LogMessage}",
                    logLocalizer["ErrorApplyingActionLog", bbex.Message]
                );
                continue;
            }
        }
        return updatedCount;
    }
}
