using System.Runtime.ExceptionServices;
using System.Text.Json;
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

public class TransactionImportService(
    UserDataContext userDataContext,
    ITransactionService transactionService,
    INowProvider nowProvider,
    IStringLocalizer<ResponseStrings> responseLocalizer,
    IStringLocalizer<LogStrings> logLocalizer,
    ILogger<TransactionImportService> logger,
    INotificationDispatcher notificationDispatcher,
    INotificationActivityService notificationActivityService
) : ITransactionImportService
{
    private const int BatchSize = 100;
    private const int MaxNotificationImportErrorDetailsLength = 2000;
    private static readonly TimeSpan JobLeaseDuration = TimeSpan.FromMinutes(10);

    public async Task<TransactionImportJobResponse> EnqueueAsync(
        Guid userGuid,
        ITransactionImportRequest request,
        string? idempotencyKey = null
    )
    {
        var transactions = request
            .Transactions.Select(transaction => new TransactionImport
            {
                ID = transaction.ID ?? Guid.NewGuid(),
                Date = transaction.Date,
                MerchantName = transaction.MerchantName,
                Category = transaction.Category,
                Amount = transaction.Amount,
                Notes = transaction.Notes,
                Account = transaction.Account,
            })
            .ToList();
        var accountNameToIdMap = request.AccountNameToIDMap.ToList();
        var normalizedIdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey)
            ? null
            : idempotencyKey.Trim();

        if (normalizedIdempotencyKey?.Length > TransactionImportJob.MaxIdempotencyKeyLength)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "TransactionImportIdempotencyKeyTooLongLog",
                    TransactionImportJob.MaxIdempotencyKeyLength
                ]
            );
            throw new BudgetBoardServiceException(
                responseLocalizer[
                    "TransactionImportIdempotencyKeyTooLongError",
                    TransactionImportJob.MaxIdempotencyKeyLength
                ]
            );
        }

        if (normalizedIdempotencyKey is not null)
        {
            var existingJob = await userDataContext.TransactionImportJobs.FirstOrDefaultAsync(job =>
                job.UserID == userGuid && job.IdempotencyKey == normalizedIdempotencyKey
            );
            if (existingJob is not null)
            {
                return ToResponse(existingJob);
            }
        }

        var now = nowProvider.UtcNow;
        var job = new TransactionImportJob
        {
            UserID = userGuid,
            Status = TransactionImportJobStatus.Pending,
            Payload = JsonSerializer.Serialize(
                new TransactionImportRequest
                {
                    Transactions = transactions,
                    AccountNameToIDMap = accountNameToIdMap,
                }
            ),
            IdempotencyKey = normalizedIdempotencyKey,
            TotalCount = transactions.Count,
            CreatedAt = now,
        };

        userDataContext.TransactionImportJobs.Add(job);
        try
        {
            await userDataContext.SaveChangesAsync();
        }
        catch (DbUpdateException) when (normalizedIdempotencyKey is not null)
        {
            userDataContext.ChangeTracker.Clear();
            var existingJob = await userDataContext.TransactionImportJobs.FirstOrDefaultAsync(
                importJob =>
                    importJob.UserID == userGuid
                    && importJob.IdempotencyKey == normalizedIdempotencyKey
            );
            if (existingJob is null)
            {
                throw;
            }

            return ToResponse(existingJob);
        }

        return ToResponse(job);
    }

    public async Task<TransactionImportJobResponse?> ReadStatusAsync(Guid userGuid, Guid jobId)
    {
        var job = await userDataContext
            .TransactionImportJobs.AsNoTracking()
            .FirstOrDefaultAsync(importJob =>
                importJob.ID == jobId && importJob.UserID == userGuid
            );

        return job is null ? null : ToResponse(job);
    }

    public async Task<TransactionImportJobResponse?> RequestCancellationAsync(
        Guid userGuid,
        Guid jobId
    )
    {
        var job = await userDataContext.TransactionImportJobs.FirstOrDefaultAsync(importJob =>
            importJob.ID == jobId && importJob.UserID == userGuid
        );

        if (job is null)
        {
            return null;
        }

        if (IsTerminalStatus(job.Status))
        {
            return ToResponse(job);
        }

        job.CancellationRequestedAt ??= nowProvider.UtcNow;
        if (job.Status == TransactionImportJobStatus.Pending)
        {
            job.Status = TransactionImportJobStatus.Cancelled;
            job.CompletedAt = nowProvider.UtcNow;
            job.LastHeartbeatAt = null;
            job.LeaseExpiresAt = null;
        }

        await userDataContext.SaveChangesAsync();
        return ToResponse(job);
    }

    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        var job = await ClaimNextJobAsync(cancellationToken);
        if (job is null)
        {
            return false;
        }

        await using var notificationScope = await notificationActivityService.BeginAsync(
            job.UserID
        );

        try
        {
            await RunJobAsync(job, notificationScope, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await notificationScope.CompleteAsync();
            throw;
        }
        catch (Exception exception)
        {
            await FailJobAsync(job.ID, exception, notificationScope, cancellationToken);
        }

        return true;
    }

    private async Task RunJobAsync(
        TransactionImportJob job,
        INotificationActivityScope notificationScope,
        CancellationToken cancellationToken
    )
    {
        var request =
            JsonSerializer.Deserialize<TransactionImportRequest>(job.Payload)
            ?? throw new InvalidOperationException("The import payload could not be read.");

        var transactions = request.Transactions.ToList();
        var errors = new List<string>();
        for (var offset = 0; offset < transactions.Count; offset += BatchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var batch = transactions.Skip(offset).Take(BatchSize).ToList();
            var (succeededCount, failedCount) = await ImportBatchAsync(
                job,
                batch,
                request.AccountNameToIDMap,
                offset,
                errors,
                cancellationToken
            );

            await UpdateProgressAsync(
                job.ID,
                offset + batch.Count,
                succeededCount,
                failedCount,
                errors,
                cancellationToken
            );

            if (await IsCancellationRequestedAsync(job.ID, cancellationToken))
            {
                await CancelJobAsync(job.ID, cancellationToken);
                await notificationScope.CompleteAsync();
                return;
            }
        }

        await CompleteJobAsync(job.ID, errors, cancellationToken);
        await notificationScope.CompleteAsync();
        if (errors.Count > 0)
        {
            await NotifyImportFailureIfCompletedAsync(job.ID, job.UserID, errors);
        }
    }

    /// <summary>
    /// Imports a batch in one go, falling back to one row at a time so that a bad row only fails
    /// itself.
    /// </summary>
    private async Task<(int Succeeded, int Failed)> ImportBatchAsync(
        TransactionImportJob job,
        List<TransactionImport> batch,
        IEnumerable<AccountNameToIDKeyValuePair> accountNameToIDMap,
        int offset,
        List<string> errors,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await ImportRowsAsync(job.UserID, batch, accountNameToIDMap);
            return (batch.Count, 0);
        }
        catch (Exception batchException)
        {
            userDataContext.ChangeTracker.Clear();
            logger.LogWarning(
                batchException,
                "{LogMessage}",
                logLocalizer["TransactionImportBatchFailedLog", job.ID, offset]
            );
        }

        var succeededCount = 0;
        var failedCount = 0;
        foreach (var (transaction, index) in batch.Select((row, index) => (row, index)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await ImportRowsAsync(job.UserID, [transaction], accountNameToIDMap);
                succeededCount++;
            }
            catch (Exception rowException)
            {
                failedCount++;
                var rowNumber = offset + index + 1;
                logger.LogWarning(
                    rowException,
                    "{LogMessage}",
                    logLocalizer["TransactionImportRowFailedLog", job.ID, rowNumber]
                );
                if (errors.Count < 10)
                {
                    errors.Add(
                        responseLocalizer[
                            "TransactionImportRowError",
                            rowNumber,
                            GetImportErrorMessage(rowException)
                        ]
                    );
                }
            }
            finally
            {
                userDataContext.ChangeTracker.Clear();
            }
        }

        return (succeededCount, failedCount);
    }

    private Task ImportRowsAsync(
        Guid userId,
        IEnumerable<TransactionImport> rows,
        IEnumerable<AccountNameToIDKeyValuePair> accountNameToIDMap
    ) =>
        transactionService.ImportTransactionsAsync(
            userId,
            new TransactionImportRequest
            {
                Transactions = rows,
                AccountNameToIDMap = accountNameToIDMap,
            }
        );

    private async Task FailJobAsync(
        Guid jobId,
        Exception exception,
        INotificationActivityScope notificationScope,
        CancellationToken cancellationToken
    )
    {
        logger.LogError(
            exception,
            "{LogMessage}",
            logLocalizer["TransactionImportJobFailedLog", jobId]
        );

        userDataContext.ChangeTracker.Clear();
        var job = await userDataContext.TransactionImportJobs.FindAsync([jobId], cancellationToken);
        if (job is null)
        {
            ExceptionDispatchInfo.Capture(exception).Throw();
        }

        job.Status = TransactionImportJobStatus.Failed;
        job.ErrorMessage = GetImportErrorMessage(exception);
        job.CompletedAt = nowProvider.UtcNow;
        job.LastHeartbeatAt = null;
        job.LeaseExpiresAt = null;
        await userDataContext.SaveChangesAsync(cancellationToken);
        await notificationScope.CompleteAsync();
        await NotifyImportFailureAsync(
            job.UserID,
            job.TotalCount,
            FormatNotificationErrorDetails([job.ErrorMessage])
        );
    }

    private async Task NotifyImportFailureIfCompletedAsync(
        Guid jobId,
        Guid userId,
        IReadOnlyCollection<string> errors
    )
    {
        try
        {
            var failedCount = await userDataContext
                .TransactionImportJobs.AsNoTracking()
                .Where(job =>
                    job.ID == jobId && job.Status == TransactionImportJobStatus.CompletedWithErrors
                )
                .Select(job => (int?)job.FailedCount)
                .SingleOrDefaultAsync();
            if (failedCount is > 0)
            {
                await NotifyImportFailureAsync(
                    userId,
                    failedCount.Value,
                    FormatNotificationErrorDetails(errors)
                );
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "TransactionImportNotificationCheckFailedLog",
                    exception.GetType().Name
                ]
            );
        }
    }

    private async Task NotifyImportFailureAsync(Guid userId, int failedCount, string? errorDetails)
    {
        try
        {
            await notificationDispatcher.DispatchAsync(
                new NotificationEvent(
                    userId,
                    NotificationEventTypes.ImportFailed,
                    failedCount > 0
                        ? responseLocalizer["NotificationImportFailureWithErrorCount", failedCount]
                        : responseLocalizer["NotificationImportFailure"],
                    errorDetails
                )
            );
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "TransactionImportNotificationDispatchFailedLog",
                    exception.GetType().Name
                ]
            );
        }
    }

    /// <summary>
    /// Only messages written for the user are passed on, since others can expose database details.
    /// </summary>
    private string GetImportErrorMessage(Exception exception) =>
        exception is BudgetBoardServiceException
            ? exception.Message
            : responseLocalizer[
                "NotificationUnexpectedImportError",
                exception.GetType().Name
            ].Value;

    private static string? FormatNotificationErrorDetails(IReadOnlyCollection<string> errors)
    {
        var details = string.Join(Environment.NewLine, errors);
        if (string.IsNullOrWhiteSpace(details))
        {
            return null;
        }

        return details.Length <= MaxNotificationImportErrorDetailsLength
            ? details
            : details[..(MaxNotificationImportErrorDetailsLength - 1)] + "…";
    }

    private async Task UpdateProgressAsync(
        Guid jobId,
        int processedCount,
        int succeededCount,
        int failedCount,
        IReadOnlyList<string> errors,
        CancellationToken cancellationToken
    )
    {
        userDataContext.ChangeTracker.Clear();
        var job = await userDataContext.TransactionImportJobs.FindAsync([jobId], cancellationToken);
        if (job is null)
        {
            throw new InvalidOperationException($"Transaction import job {jobId} was not found.");
        }

        job.ProcessedCount = processedCount;
        job.SucceededCount += succeededCount;
        job.FailedCount += failedCount;
        job.ErrorMessage = errors.Count == 0 ? null : string.Join(" ", errors);
        job.LastHeartbeatAt = nowProvider.UtcNow;
        job.LeaseExpiresAt = job.LastHeartbeatAt.Value.Add(JobLeaseDuration);
        await userDataContext.SaveChangesAsync(cancellationToken);
    }

    private async Task CompleteJobAsync(
        Guid jobId,
        IReadOnlyList<string> errors,
        CancellationToken cancellationToken
    )
    {
        userDataContext.ChangeTracker.Clear();
        var completedAt = nowProvider.UtcNow;
        var completedStatus =
            errors.Count == 0
                ? TransactionImportJobStatus.Completed
                : TransactionImportJobStatus.CompletedWithErrors;

        if (!userDataContext.Database.IsRelational())
        {
            var nonRelationalJob = await userDataContext.TransactionImportJobs.FindAsync(
                [jobId],
                cancellationToken
            );
            if (nonRelationalJob is null)
            {
                throw new InvalidOperationException(
                    $"Transaction import job {jobId} was not found."
                );
            }

            if (
                nonRelationalJob.Status == TransactionImportJobStatus.Running
                && nonRelationalJob.CancellationRequestedAt != null
            )
            {
                await CancelJobAsync(jobId, cancellationToken);
            }
            else if (nonRelationalJob.Status == TransactionImportJobStatus.Running)
            {
                nonRelationalJob.Status = completedStatus;
                nonRelationalJob.CompletedAt = completedAt;
                nonRelationalJob.LastHeartbeatAt = null;
                nonRelationalJob.LeaseExpiresAt = null;
                await userDataContext.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        var updatedCount = await userDataContext
            .TransactionImportJobs.Where(job =>
                job.ID == jobId
                && job.Status == TransactionImportJobStatus.Running
                && job.CancellationRequestedAt == null
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(job => job.Status, completedStatus)
                        .SetProperty(job => job.CompletedAt, completedAt)
                        .SetProperty(job => job.LastHeartbeatAt, (DateTime?)null)
                        .SetProperty(job => job.LeaseExpiresAt, (DateTime?)null),
                cancellationToken
            );

        if (updatedCount > 0)
        {
            return;
        }

        userDataContext.ChangeTracker.Clear();
        var job = await userDataContext.TransactionImportJobs.FindAsync([jobId], cancellationToken);
        if (job is null)
        {
            throw new InvalidOperationException($"Transaction import job {jobId} was not found.");
        }

        if (job.Status == TransactionImportJobStatus.Running && job.CancellationRequestedAt != null)
        {
            await CancelJobAsync(jobId, cancellationToken);
        }
    }

    private async Task<bool> IsCancellationRequestedAsync(
        Guid jobId,
        CancellationToken cancellationToken
    )
    {
        return await userDataContext
            .TransactionImportJobs.AsNoTracking()
            .AnyAsync(
                job => job.ID == jobId && job.CancellationRequestedAt != null,
                cancellationToken
            );
    }

    private async Task CancelJobAsync(Guid jobId, CancellationToken cancellationToken)
    {
        userDataContext.ChangeTracker.Clear();
        var job = await userDataContext.TransactionImportJobs.FindAsync([jobId], cancellationToken);
        if (job is null)
        {
            throw new InvalidOperationException($"Transaction import job {jobId} was not found.");
        }

        if (IsTerminalStatus(job.Status))
        {
            return;
        }

        job.Status = TransactionImportJobStatus.Cancelled;
        job.CompletedAt ??= nowProvider.UtcNow;
        job.LastHeartbeatAt = null;
        job.LeaseExpiresAt = null;
        await userDataContext.SaveChangesAsync(cancellationToken);
    }

    private async Task<TransactionImportJob?> ClaimNextJobAsync(CancellationToken cancellationToken)
    {
        var now = nowProvider.UtcNow;
        var expiredJobs = userDataContext.TransactionImportJobs.Where(job =>
            job.Status == TransactionImportJobStatus.Running
            && job.LeaseExpiresAt != null
            && job.LeaseExpiresAt < now
        );

        if (userDataContext.Database.IsRelational())
        {
            await ReleaseExpiredJobsAsync(expiredJobs, now, cancellationToken);
            return await ClaimWithRowLockAsync(now, cancellationToken);
        }

        await ReleaseExpiredTrackedJobsAsync(expiredJobs, now, cancellationToken);
        return await ClaimTrackedJobAsync(now, cancellationToken);
    }

    private static async Task ReleaseExpiredJobsAsync(
        IQueryable<TransactionImportJob> expiredJobs,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        await expiredJobs
            .Where(job => job.CancellationRequestedAt != null)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(job => job.Status, TransactionImportJobStatus.Cancelled)
                        .SetProperty(job => job.CompletedAt, now)
                        .SetProperty(job => job.LeaseExpiresAt, (DateTime?)null)
                        .SetProperty(job => job.LastHeartbeatAt, (DateTime?)null),
                cancellationToken
            );
        await expiredJobs
            .Where(job => job.CancellationRequestedAt == null)
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(job => job.Status, TransactionImportJobStatus.Pending)
                        .SetProperty(job => job.LeaseExpiresAt, (DateTime?)null)
                        .SetProperty(job => job.LastHeartbeatAt, (DateTime?)null),
                cancellationToken
            );
    }

    private async Task ReleaseExpiredTrackedJobsAsync(
        IQueryable<TransactionImportJob> expiredJobs,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        foreach (var expiredJob in await expiredJobs.ToListAsync(cancellationToken))
        {
            if (expiredJob.CancellationRequestedAt != null)
            {
                expiredJob.Status = TransactionImportJobStatus.Cancelled;
                expiredJob.CompletedAt = now;
            }
            else
            {
                expiredJob.Status = TransactionImportJobStatus.Pending;
            }
            expiredJob.LeaseExpiresAt = null;
            expiredJob.LastHeartbeatAt = null;
        }

        await userDataContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Locks the oldest pending job so that two workers cannot both claim it.
    /// </summary>
    private async Task<TransactionImportJob?> ClaimWithRowLockAsync(
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        var executionStrategy = userDataContext.Database.CreateExecutionStrategy();
        return await executionStrategy.ExecuteAsync(async () =>
        {
            await using var databaseTransaction =
                await userDataContext.Database.BeginTransactionAsync(cancellationToken);
            var job = await userDataContext
                .TransactionImportJobs.FromSqlRaw(
                    """
                    SELECT *
                    FROM "TransactionImportJob"
                    WHERE "Status" = 'Pending'
                    ORDER BY "CreatedAt"
                    FOR UPDATE SKIP LOCKED
                    LIMIT 1
                    """
                )
                .FirstOrDefaultAsync(cancellationToken);

            if (job is not null)
            {
                await MarkClaimedAsync(job, now, cancellationToken);
            }

            await databaseTransaction.CommitAsync(cancellationToken);
            return job;
        });
    }

    private async Task<TransactionImportJob?> ClaimTrackedJobAsync(
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        var job = await userDataContext
            .TransactionImportJobs.Where(importJob =>
                importJob.Status == TransactionImportJobStatus.Pending
            )
            .OrderBy(importJob => importJob.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (job is not null)
        {
            await MarkClaimedAsync(job, now, cancellationToken);
        }

        return job;
    }

    private async Task MarkClaimedAsync(
        TransactionImportJob job,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        job.Status = TransactionImportJobStatus.Running;
        job.AttemptCount++;
        job.StartedAt ??= now;
        job.LastHeartbeatAt = now;
        job.LeaseExpiresAt = now.Add(JobLeaseDuration);
        await userDataContext.SaveChangesAsync(cancellationToken);
    }

    private static TransactionImportJobResponse ToResponse(TransactionImportJob job) =>
        new()
        {
            ID = job.ID,
            Status = EnumText<TransactionImportJobStatus>.From(job.Status),
            TotalCount = job.TotalCount,
            ProcessedCount = job.ProcessedCount,
            SucceededCount = job.SucceededCount,
            FailedCount = job.FailedCount,
            CreatedAt = job.CreatedAt,
            StartedAt = job.StartedAt,
            CompletedAt = job.CompletedAt,
            ErrorMessage = job.ErrorMessage,
            CancellationRequested = job.CancellationRequestedAt != null,
        };

    private static bool IsTerminalStatus(TransactionImportJobStatus status) =>
        status
            is TransactionImportJobStatus.Completed
                or TransactionImportJobStatus.CompletedWithErrors
                or TransactionImportJobStatus.Failed
                or TransactionImportJobStatus.Cancelled;
}
