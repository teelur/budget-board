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

public class AutomaticTransactionCategorizerService(
    ILogger<IAutomaticTransactionCategorizerService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer
) : IAutomaticTransactionCategorizerService
{
    /// <inheritdoc />
    public async Task TrainCategorizerAsync(Guid userGuid, ITrainAutoCategorizerRequest request)
    {
        var userData = await GetUserWithTransactionsAsync(userGuid);
        var userSettings = userData.UserSettings;
        if (userSettings == null)
        {
            logger.LogError("{LogMessage}", logLocalizer["UserSettingsNotFoundLog"]);
            throw new BudgetBoardServiceException(responseLocalizer["UserSettingsNotFoundError"]);
        }

        // Training data needs to be non-deleted and have a merchant name and be categorized
        var trainingTransactions = userData
            .Accounts.Where(a => a.Deleted is null)
            .Select(a => a.Transactions)
            .SelectMany(c => c)
            .Where(t =>
                t.Deleted is null
                && t.Category is not null
                && !string.IsNullOrEmpty(t.Category)
                && t.MerchantName is not null
                && !string.IsNullOrEmpty(t.MerchantName)
            );
        if (request.StartDate is DateOnly startDate)
        {
            trainingTransactions = trainingTransactions.Where(t => t.Date >= startDate);
        }
        if (request.EndDate is DateOnly endDate)
        {
            trainingTransactions = trainingTransactions.Where(t => t.Date <= endDate);
        }

        if (!trainingTransactions.Any())
        {
            throw new BudgetBoardServiceException(
                responseLocalizer["AutoCategorizerTrainingNoTransactions"]
            );
        }

        var mlModel = AutomaticTransactionCategorizerHelper.Train(trainingTransactions);

        // Saved together with the settings below, so the two cannot get out of step.
        var storedModel = await userDataContext.AutoCategorizerModels.FindAsync(userGuid);
        if (storedModel is null)
        {
            userDataContext.AutoCategorizerModels.Add(
                new AutoCategorizerModel { UserID = userGuid, Data = mlModel }
            );
        }
        else
        {
            storedModel.Data = mlModel;
        }

        userSettings.AutoCategorizerLastTrained = DateOnly.FromDateTime(nowProvider.Now);
        userSettings.AutoCategorizerModelStartDate = trainingTransactions.Min(t => t.Date);
        userSettings.AutoCategorizerModelEndDate = trainingTransactions.Max(t => t.Date);

        await userDataContext.SaveChangesAsync();
    }

    public async Task AutoCategorizeTransactionAsync(Guid userGuid, Transaction transaction)
    {
        // The model already holds what it learned, so no past transactions are needed.
        var userData = await GetUserAsync(userGuid, users => users);
        var autoCategorizer =
            await AutomaticTransactionCategorizerHelper.CreateAutoCategorizerAsync(
                userDataContext,
                userData
            );
        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);

        if (autoCategorizer is not null)
        {
            if (
                TryPredictCategory(autoCategorizer, userData, transaction, allCategories)
                is var (category, subcategory)
            )
            {
                (transaction.Category, transaction.Subcategory) = (category, subcategory);
            }
        }
    }

    /// <inheritdoc />
    public async Task<AutoCategorizerPredictions> PredictUncategorizedTransactionsAsync(
        Guid userGuid
    )
    {
        var userData = await GetUserWithTransactionsAsync(userGuid);

        // Running manually only needs a trained model, even if new transactions are not
        // being categorized automatically.
        var autoCategorizer = await AutomaticTransactionCategorizerHelper.LoadAutoCategorizerAsync(
            userDataContext,
            userData
        );
        if (autoCategorizer is null)
        {
            logger.LogError("{LogMessage}", logLocalizer["AutoCategorizerRunNotTrainedLog"]);
            throw new BudgetBoardServiceException(
                responseLocalizer["AutoCategorizerRunNotTrainedError"]
            );
        }

        var allCategories = TransactionCategoriesHelpers.GetAllTransactionCategories(userData);
        var uncategorizedTransactions = userData
            .Accounts.Where(a => a.Deleted is null && !a.HideTransactions && !a.HideAccount)
            .SelectMany(a => a.Transactions)
            .Where(t => t.Deleted is null && string.IsNullOrEmpty(t.Category))
            .ToList();

        var updates = new List<ITransactionUpdateRequest>();
        foreach (var transaction in uncategorizedTransactions)
        {
            if (
                TryPredictCategory(autoCategorizer, userData, transaction, allCategories)
                is var (category, subcategory)
            )
            {
                updates.Add(
                    new TransactionUpdateRequest
                    {
                        ID = transaction.ID,
                        Category = new OptionalField<string?>(category),
                        Subcategory = new OptionalField<string?>(subcategory),
                    }
                );
            }
        }

        return new AutoCategorizerPredictions(updates, uncategorizedTransactions.Count);
    }

    /// <summary>
    /// Predicts the category of a transaction, or returns null if there is no prediction that
    /// meets the user's minimum probability.
    /// </summary>
    private (string Category, string Subcategory)? TryPredictCategory(
        AutomaticTransactionCategorizerHelper autoCategorizer,
        ApplicationUser userData,
        Transaction transaction,
        IEnumerable<ITransactionCategory> allCategories
    )
    {
        if (string.IsNullOrEmpty(transaction.MerchantName))
        {
            return null;
        }

        var (predictionCategory, predictionProbability) = autoCategorizer.PredictCategory(
            transaction
        );

        logger.LogInformation(
            "{LogMessage}",
            logLocalizer[
                "AutoCategorizerPredictionLog",
                predictionCategory,
                predictionProbability,
                transaction.MerchantName,
                transaction.Account?.Name ?? "Unknown Account",
                transaction.Amount
            ]
        );

        var minimumProbabilityPercentage = userData
            .UserSettings!
            .AutoCategorizerMinimumProbabilityPercentage;
        if (predictionProbability < minimumProbabilityPercentage / 100f)
        {
            logger.LogInformation(
                "{LogMessage}",
                logLocalizer[
                    "AutoCategorizerPredictionBelowThresholdLog",
                    predictionCategory,
                    predictionProbability,
                    minimumProbabilityPercentage,
                    transaction.MerchantName,
                    transaction.Amount
                ]
            );
            return null;
        }

        var (category, subcategory) = TransactionCategoriesHelpers.GetFullCategory(
            predictionCategory,
            allCategories
        );

        // The model can still predict a category that has since been removed.
        return string.IsNullOrEmpty(category) ? null : (category, subcategory);
    }

    private Task<ApplicationUser> GetUserWithTransactionsAsync(Guid id) =>
        GetUserAsync(id, users => users.Include(u => u.Accounts).ThenInclude(a => a.Transactions));

    private async Task<ApplicationUser> GetUserAsync(
        Guid id,
        Func<IQueryable<ApplicationUser>, IQueryable<ApplicationUser>> include
    )
    {
        return await UserDataServiceHelper.GetCurrentUserAsync(
            userDataContext,
            logger,
            logLocalizer,
            responseLocalizer,
            id,
            users =>
                include(users).Include(u => u.TransactionCategories).Include(u => u.UserSettings)
        );
    }
}
