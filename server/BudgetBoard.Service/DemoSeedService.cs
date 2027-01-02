using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Service.Resources;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace BudgetBoard.Service;

public class DemoSeedService(
    ILogger<DemoSeedService> logger,
    UserDataContext userDataContext,
    INowProvider nowProvider,
    UserManager<ApplicationUser> userManager,
    IStringLocalizer<LogStrings> logLocalizer,
    ITransactionService transactionService,
    IRecurringRuleService recurringRuleService,
    IWidgetSettingsService widgetSettingsService
) : IDemoSeedService
{
    private const int MonthsOfData = 6;

    private static readonly (
        string Category,
        string Subcategory,
        string Merchant,
        decimal Min,
        decimal Max,
        bool IsExpense
    )[] TransactionPool =
    [
        ("Income", "Paycheck", "Employer Direct Deposit", 2400m, 3200m, false),
        ("Food & Dining", "Groceries", "Whole Foods Market", 40m, 180m, true),
        ("Food & Dining", "Groceries", "Trader Joe's", 25m, 110m, true),
        ("Food & Dining", "Coffee Shops", "Starbucks", 4m, 12m, true),
        ("", "", "Square *Unknown Vendor", 10m, 60m, true),
        ("Food & Dining", "Restaurants", "Chipotle", 8m, 22m, true),
        ("Food & Dining", "Restaurants", "Local Bistro", 18m, 65m, true),
        ("Auto & Transport", "Gas & Fuel", "Shell", 30m, 80m, true),
        ("Auto & Transport", "Ride Share", "Uber", 8m, 35m, true),
        ("Auto & Transport", "Parking", "ParkMobile", 5m, 25m, true),
        ("Shopping", "Household", "Amazon", 12m, 240m, true),
        ("", "", "ACH Debit 4837291", 20m, 150m, true),
        ("Shopping", "Clothing", "Target", 15m, 120m, true),
        ("Shopping", "Electronics & Software", "Best Buy", 25m, 600m, true),
        ("Entertainment", "Movies", "Netflix", 15m, 20m, true),
        ("Entertainment", "Music", "Spotify", 9m, 11m, true),
        ("Entertainment", "Movies", "AMC Theatres", 10m, 28m, true),
        ("Bills & Utilities", "Utilities", "City Electric Co.", 60m, 160m, true),
        ("Bills & Utilities", "Internet", "Comcast", 55m, 80m, true),
        ("", "", "Online Purchase 9921", 5m, 80m, true),
        ("Bills & Utilities", "Mobile Phone", "Verizon", 45m, 90m, true),
        ("Health & Fitness", "Pharmacy", "CVS Pharmacy", 8m, 75m, true),
        ("Health & Fitness", "Gym", "LA Fitness", 25m, 45m, true),
    ];

    /// <inheritdoc />
    public async Task<List<string>> ResetAndSeedAsync()
    {
        List<string> errors = [];

        logger.LogInformation("{LogMessage}", logLocalizer["DemoResetDeletingUsersLog"].Value);
        errors.AddRange(await DeleteAllUsersAsync());

        logger.LogInformation("{LogMessage}", logLocalizer["DemoResetSeedingLog"].Value);
        errors.AddRange(await SeedDemoUserAsync());

        logger.LogInformation("{LogMessage}", logLocalizer["DemoResetCompleteLog"].Value);

        return errors;
    }

    private async Task<List<string>> DeleteAllUsersAsync()
    {
        List<string> errors = [];
        var users = userManager.Users.ToList();
        foreach (var user in users)
        {
            var result = await userManager.DeleteAsync(user);
            if (!result.Succeeded)
            {
                errors.AddRange(result.Errors.Select(e => e.Description));
                logger.LogError(
                    logLocalizer["DemoResetDeleteUserFailedLog"].Value,
                    user.Email,
                    string.Join(", ", errors)
                );
            }
        }
        return errors;
    }

    private async Task<List<string>> SeedDemoUserAsync()
    {
        List<string> errors = [];

        // I'm just going to hardcode these values, since it's extremely unlikely anyone would want to override this.
        var demoUsername = "demo";
        var demoPassword = "demo";

        var user = new ApplicationUser
        {
            // Fixed GUID so that login sessions and tokens remain valid after a demo reset.
            Id = new Guid("00000000-0000-0000-0000-000000000001"),
            UserName = demoUsername,
        };

        var createResult = await userManager.CreateAsync(user, demoPassword);
        if (!createResult.Succeeded)
        {
            errors = [.. createResult.Errors.Select(e => e.Description)];
            logger.LogError(
                logLocalizer["DemoResetCreateUserFailedLog"].Value,
                string.Join(", ", errors)
            );
            return errors;
        }

        await SeedUserDataAsync(user);
        return errors;
    }

    private async Task SeedUserDataAsync(ApplicationUser user)
    {
        var rng = new Random();

        userDataContext.UserSettings.Add(new UserSettings { UserID = user.Id });

        SeedUserAccounts(user);
        await userDataContext.SaveChangesAsync();

        var checking = userDataContext.Accounts.First(a =>
            a.UserID == user.Id && a.Name == "Checking"
        );

        var creditCard = userDataContext.Accounts.First(a =>
            a.UserID == user.Id && a.Name == "Visa Rewards"
        );

        await SeedRecurringRuleDataAsync(user, checking, creditCard);

        await SeedAccountDataAsync(
            user.Id,
            checking.ID,
            rng,
            initialBalance: 4_200m,
            includeIncome: true,
            expenseFrequencyPerMonth: 18
        );

        var savings = userDataContext.Accounts.First(a =>
            a.UserID == user.Id && a.Name == "Savings"
        );
        await SeedAccountDataAsync(
            user.Id,
            savings.ID,
            rng,
            initialBalance: 12_500m,
            includeIncome: false,
            expenseFrequencyPerMonth: 0,
            savingsTransferAmount: 400m
        );

        await SeedAccountDataAsync(
            user.Id,
            creditCard.ID,
            rng,
            initialBalance: -620m,
            includeIncome: false,
            expenseFrequencyPerMonth: 14
        );

        var investment = userDataContext.Accounts.First(a =>
            a.UserID == user.Id && a.Name == "Brokerage"
        );
        await SeedAccountDataAsync(
            user.Id,
            investment.ID,
            rng,
            initialBalance: 31_000m,
            includeIncome: false,
            expenseFrequencyPerMonth: 0,
            monthlyGrowthRate: 0.007m
        );

        SeedAssetData(user);
        SeedGoalData(
            user,
            userDataContext.Accounts.First(a => a.UserID == user.Id && a.Name == "Savings").ID
        );
        SeedBudgetData(user);
        await SeedWidgetSettingsDataAsync(user);

        await userDataContext.SaveChangesAsync();
    }

    private async Task SeedRecurringRuleDataAsync(
        ApplicationUser user,
        Account checking,
        Account creditCard
    )
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var startDate = new DateOnly(today.Year, today.Month, 1)
            .AddMonths(-(MonthsOfData - 1))
            .AddDays(4);
        var monthlyCadence = new RecurringCadence
        {
            Version = 1,
            Unit = RecurringCadenceUnitValues.Month,
            Interval = 1,
        };

        await recurringRuleService.CreateRecurringRuleAsync(
            user.Id,
            new RecurringRuleCreateRequest
            {
                AccountID = checking.ID,
                MerchantName = "Comcast",
                Category = "Bills & Utilities",
                Subcategory = "Internet",
                Cadence = monthlyCadence,
                StartDate = startDate,
                AmountMode = RecurringAmountModeValues.Automatic,
                Amount = -69.99m,
            }
        );

        await recurringRuleService.CreateRecurringRuleAsync(
            user.Id,
            new RecurringRuleCreateRequest
            {
                AccountID = creditCard.ID,
                MerchantName = "Netflix",
                Category = "Entertainment",
                Subcategory = "Movies",
                Cadence = monthlyCadence,
                StartDate = startDate,
                AmountMode = RecurringAmountModeValues.Fixed,
                Amount = -17.99m,
            }
        );
    }

    private void SeedUserAccounts(ApplicationUser user)
    {
        var greenfieldBank = new Institution
        {
            Name = "Greenfield Bank",
            Index = 0,
            UserID = user.Id,
        };
        var summitCredit = new Institution
        {
            Name = "Summit Credit Union",
            Index = 1,
            UserID = user.Id,
        };

        userDataContext.Institutions.AddRange(greenfieldBank, summitCredit);

        var checking = new Account
        {
            Name = "Checking",
            Type = "Checking",
            InstitutionID = greenfieldBank.ID,
            Source = AccountSource.Manual,
            Index = 0,
            UserID = user.Id,
        };
        var savings = new Account
        {
            Name = "Savings",
            Type = "Savings",
            InstitutionID = greenfieldBank.ID,
            Source = AccountSource.Manual,
            Index = 1,
            UserID = user.Id,
        };
        var creditCard = new Account
        {
            Name = "Visa Rewards",
            Type = "Credit Card",
            InstitutionID = summitCredit.ID,
            Source = AccountSource.Manual,
            Index = 2,
            UserID = user.Id,
        };
        var investment = new Account
        {
            Name = "Brokerage",
            Type = "Investment",
            InstitutionID = summitCredit.ID,
            Source = AccountSource.Manual,
            Index = 3,
            UserID = user.Id,
        };

        userDataContext.Accounts.AddRange(checking, savings, creditCard, investment);
    }

    private async Task SeedAccountDataAsync(
        Guid userId,
        Guid accountId,
        Random rng,
        decimal initialBalance,
        bool includeIncome,
        int expenseFrequencyPerMonth,
        decimal savingsTransferAmount = 0m,
        decimal monthlyGrowthRate = 0m
    )
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Seed an initial balance so the transaction service can build on it.
        var firstMonth = today.AddMonths(-(MonthsOfData - 1));
        var initialBalanceDate = new DateOnly(firstMonth.Year, firstMonth.Month, 1).AddDays(-1);
        userDataContext.Balances.Add(
            new Balance
            {
                Amount = initialBalance,
                Date = initialBalanceDate,
                AccountID = accountId,
            }
        );
        await userDataContext.SaveChangesAsync();

        // Used only to compute monthly investment growth; the service tracks the real balance.
        decimal growthBase = initialBalance;

        for (int monthOffset = MonthsOfData - 1; monthOffset >= 0; monthOffset--)
        {
            var month = today.AddMonths(-monthOffset);
            var firstDay = new DateOnly(month.Year, month.Month, 1);
            var lastDay = new DateOnly(
                month.Year,
                month.Month,
                DateTime.DaysInMonth(month.Year, month.Month)
            );
            // Don't generate transactions in the future
            var endDay = monthOffset == 0 ? today : lastDay;

            if (includeIncome)
            {
                await SeedPaychecksAsync(userId, accountId, rng, firstDay, endDay);
            }

            if (savingsTransferAmount > 0)
            {
                await SeedSavingsTransferAsync(
                    userId,
                    accountId,
                    savingsTransferAmount,
                    firstDay,
                    endDay
                );
            }

            if (monthlyGrowthRate > 0)
            {
                growthBase += await SeedGrowthAsync(
                    userId,
                    accountId,
                    rng,
                    Math.Round(growthBase * monthlyGrowthRate, 2),
                    firstDay,
                    endDay
                );
            }

            if (expenseFrequencyPerMonth > 0)
            {
                await SeedExpensesAsync(
                    userId,
                    accountId,
                    rng,
                    expenseFrequencyPerMonth,
                    firstDay,
                    endDay
                );
            }
        }
    }

    private async Task SeedPaychecksAsync(
        Guid userId,
        Guid accountId,
        Random rng,
        DateOnly firstDay,
        DateOnly endDay
    )
    {
        var income = TransactionPool.First(t => t.Category == "Income");

        // Paid on the 1st and 15th.
        foreach (var paydayOffset in new[] { 0, 14 })
        {
            var transactionDate = firstDay.AddDays(paydayOffset);
            if (transactionDate > endDay)
                continue;

            await CreateDemoTransactionAsync(
                userId,
                accountId,
                GenerateRandomDecimal(rng, income.Min, income.Max),
                transactionDate,
                income.Category,
                income.Subcategory,
                income.Merchant
            );
        }
    }

    private async Task SeedSavingsTransferAsync(
        Guid userId,
        Guid accountId,
        decimal amount,
        DateOnly firstDay,
        DateOnly endDay
    )
    {
        var transferDate = firstDay.AddDays(2);
        if (transferDate > endDay)
        {
            return;
        }

        await CreateDemoTransactionAsync(
            userId,
            accountId,
            amount,
            transferDate,
            "Transfer",
            "",
            "Transfer from Checking"
        );
    }

    /// <summary>
    /// Adds a month of investment returns and returns the amount added.
    /// </summary>
    private async Task<decimal> SeedGrowthAsync(
        Guid userId,
        Guid accountId,
        Random rng,
        decimal amount,
        DateOnly firstDay,
        DateOnly endDay
    )
    {
        var growthDate = firstDay.AddDays(rng.Next(1, 5));
        if (growthDate > endDay)
        {
            return 0;
        }

        await CreateDemoTransactionAsync(
            userId,
            accountId,
            amount,
            growthDate,
            "Income",
            "Interest Income",
            "Market Returns"
        );
        return amount;
    }

    private async Task SeedExpensesAsync(
        Guid userId,
        Guid accountId,
        Random rng,
        int frequencyPerMonth,
        DateOnly firstDay,
        DateOnly endDay
    )
    {
        var expensePool = TransactionPool.Where(t => t.IsExpense).ToArray();
        var transactionCount = rng.Next(
            (int)(frequencyPerMonth * 0.7),
            (int)(frequencyPerMonth * 1.3) + 1
        );
        var maxDayOffset = endDay.DayNumber - firstDay.DayNumber;

        for (var i = 0; i < transactionCount; i++)
        {
            var transactionDate = GenerateRandomDateAfter(rng, firstDay, maxDayOffset);
            var template = expensePool[rng.Next(expensePool.Length)];
            var amount = -GenerateRandomDecimal(rng, template.Min, template.Max);

            await CreateDemoTransactionAsync(
                userId,
                accountId,
                amount,
                transactionDate,
                template.Category,
                template.Subcategory,
                template.Merchant
            );
        }
    }

    private Task CreateDemoTransactionAsync(
        Guid userId,
        Guid accountId,
        decimal amount,
        DateOnly date,
        string category,
        string subcategory,
        string merchant
    ) =>
        transactionService.CreateTransactionAsync(
            userId,
            new TransactionCreateRequest
            {
                Amount = amount,
                Date = date,
                Category = category,
                Subcategory = subcategory,
                MerchantName = merchant,
                Source = "Manual",
                AccountID = accountId,
            }
        );

    private void SeedAssetData(ApplicationUser user)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var purchaseDate = today.AddYears(-2);

        var home = new Asset
        {
            Name = "Primary Residence",
            Type = "Real Estate",
            PurchaseDate = purchaseDate,
            PurchasePrice = 295_000m,
            Index = 0,
            UserID = user.Id,
        };

        // Seed 6 monthly value records showing modest appreciation.
        var baseValue = 308_000m;
        for (int i = MonthsOfData - 1; i >= 0; i--)
        {
            var month = today.AddMonths(-i);
            home.Values.Add(
                new Value
                {
                    Amount = baseValue + (MonthsOfData - 1 - i) * 2_000m,
                    Date = new DateOnly(month.Year, month.Month, 1),
                    AssetID = home.ID,
                }
            );
        }

        userDataContext.Assets.Add(home);
    }

    private void SeedGoalData(ApplicationUser user, Guid savingsAccountId)
    {
        var savingsAccount = userDataContext.Accounts.First(a => a.ID == savingsAccountId);

        userDataContext.Goals.Add(
            new Goal
            {
                Name = "Emergency Fund",
                Amount = 20_000m,
                InitialAmount = 12_500m,
                MonthlyContribution = 400m,
                CompleteDate = new DateOnly(nowProvider.Today.Year + 2, nowProvider.Today.Month, 1),
                Accounts = [savingsAccount],
                UserID = user.Id,
            }
        );
    }

    private void SeedBudgetData(ApplicationUser user)
    {
        var today = DateTime.UtcNow;
        var budgets = new (string Category, decimal Limit, bool Rollover)[]
        {
            ("Food & Dining", 500m, false),
            ("Shopping", 300m, true),
            ("Auto & Transport", 200m, true),
            ("Entertainment", 100m, false),
            ("Bills & Utilities", 250m, false),
            ("Health & Fitness", 150m, false),
            ("Income", 5000m, false),
        };

        // Seed budgets for the past 3 months
        var rolloverStartMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-2);
        for (int monthOffset = 0; monthOffset < 3; monthOffset++)
        {
            var budgetMonth = new DateOnly(today.Year, today.Month, 1).AddMonths(-monthOffset);

            foreach (var (category, limit, rollover) in budgets)
            {
                userDataContext.Budgets.Add(
                    new Budget
                    {
                        Month = budgetMonth,
                        Category = category,
                        Limit = limit,
                        RolloverStartMonth = rollover ? rolloverStartMonth : null,
                        UserID = user.Id,
                    }
                );
            }
        }
    }

    private async Task SeedWidgetSettingsDataAsync(ApplicationUser user)
    {
        foreach (var layout in WidgetSettingsHelpers.DefaultLayouts)
        {
            await widgetSettingsService.CreateWidgetSettingsAsync(
                user.Id,
                new WidgetSettingsCreateRequest
                {
                    WidgetType = layout.WidgetType,
                    LgX = layout.LgX,
                    LgY = layout.LgY,
                    LgW = layout.LgW,
                    LgH = layout.LgH,
                    SmY = layout.SmY,
                    SmH = layout.SmH,
                }
            );
        }
    }

    private static decimal GenerateRandomDecimal(Random rng, decimal min, decimal max)
    {
        var range = (double)(max - min);
        return Math.Round(min + (decimal)(rng.NextDouble() * range), 2);
    }

    private static DateOnly GenerateRandomDateAfter(Random rng, DateOnly from, int maxDayOffset) =>
        from.AddDays(rng.Next(0, maxDayOffset + 1));
}
