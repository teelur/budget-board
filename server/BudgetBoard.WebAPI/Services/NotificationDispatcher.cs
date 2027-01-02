using System.Diagnostics;
using System.Text.Json;
using BudgetBoard.Database.Data;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Services;

public sealed class NotificationDispatcher(
    UserDataContext context,
    IEnumerable<INotificationDestinationProvider> providers,
    IInboxNotificationWriter inboxWriter,
    IStringLocalizer<ApiLogStrings> logLocalizer,
    IStringLocalizer<ApiResponseStrings> responseLocalizer,
    ILogger<NotificationDispatcher> logger
) : INotificationDispatcher
{
    private const int MaxConcurrentSends = 4;
    private const int BatchTimeoutSeconds = 3;
    private readonly IReadOnlyDictionary<
        NotificationDestinationProvider,
        INotificationDestinationProvider
    > providerMap = providers.ToDictionary(provider => provider.Provider);

    public async Task<bool> HasEnabledDeliveryAsync(Guid userId, string eventType) =>
        (await GetEnabledEventTypesAsync(userId, [eventType])).Contains(eventType);

    public async Task<IReadOnlySet<string>> GetEnabledEventTypesAsync(
        Guid userId,
        IReadOnlyCollection<string> eventTypes
    )
    {
        var requestedEventTypes = eventTypes.ToHashSet(StringComparer.Ordinal);
        if (requestedEventTypes.Count == 0)
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var destinations = await context
            .NotificationDestinations.AsNoTracking()
            .Where(destination => destination.UserID == userId && destination.Enabled)
            .ToListAsync();
        var enabledEventTypes = (
            await InboxNotificationEligibility.GetEnabledEventTypesAsync(
                context,
                userId,
                requestedEventTypes
            )
        ).ToHashSet(StringComparer.Ordinal);
        foreach (var destination in destinations)
        {
            foreach (var subscribedEventType in GetSubscribedEventTypes(destination))
            {
                if (requestedEventTypes.Contains(subscribedEventType))
                {
                    enabledEventTypes.Add(subscribedEventType);
                }
            }
        }

        return enabledEventTypes;
    }

    public async Task DispatchAsync(NotificationEvent notification)
    {
        await TryDispatchAsync(notification);
    }

    public async Task<bool> TryDispatchAsync(NotificationEvent notification)
    {
        var failed = 0;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await inboxWriter.WriteAsync(notification, timeout.Token);
        }
        catch (Exception exception)
        {
            Interlocked.Exchange(ref failed, 1);
            logger.LogWarning(
                "In-app notification persistence failed ({ExceptionType})",
                exception.GetType().Name
            );
        }

        try
        {
            var destinations = await GetSubscribedDestinationsAsync(
                notification.UserId,
                notification.Type
            );
            foreach (var batch in destinations.Chunk(MaxConcurrentSends))
            {
                using var timeout = new CancellationTokenSource(
                    TimeSpan.FromSeconds(BatchTimeoutSeconds)
                );
                await Task.WhenAll(
                    batch.Select(async destination =>
                    {
                        var startedAt = Stopwatch.GetTimestamp();
                        try
                        {
                            if (
                                !await GetProvider(destination.Provider)
                                    .SendAsync(destination, notification, timeout.Token)
                            )
                            {
                                Interlocked.Exchange(ref failed, 1);
                            }
                        }
                        catch (Exception exception)
                        {
                            Interlocked.Exchange(ref failed, 1);
                            logger.LogWarning(
                                "{LogMessage}",
                                logLocalizer[
                                    "NotificationDestinationDispatchFailedWithElapsedLog",
                                    destination.Name,
                                    exception.GetType().Name,
                                    (long)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds
                                ]
                            );
                        }
                    })
                );
            }
        }
        catch (Exception exception)
        {
            Interlocked.Exchange(ref failed, 1);
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer["NotificationDispatchFailedLog", exception.GetType().Name]
            );
        }

        return failed == 0;
    }

    private async Task<List<NotificationDestination>> GetSubscribedDestinationsAsync(
        Guid userId,
        string eventType
    )
    {
        var destinations = await context
            .NotificationDestinations.AsNoTracking()
            .Where(destination => destination.UserID == userId && destination.Enabled)
            .ToListAsync();

        return destinations
            .Where(destination => IsSubscribedToEvent(destination, eventType))
            .ToList();
    }

    private bool IsSubscribedToEvent(NotificationDestination destination, string eventType) =>
        GetSubscribedEventTypes(destination).Contains(eventType);

    private string[] GetSubscribedEventTypes(NotificationDestination destination)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(destination.EventTypes)
                ?? throw new InvalidOperationException(
                    responseLocalizer["NotificationEventConfigurationInvalid"].Value
                );
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "{LogMessage}",
                logLocalizer[
                    "NotificationDestinationDispatchFailedLog",
                    destination.ID,
                    exception.GetType().Name
                ]
            );
            return [];
        }
    }

    private INotificationDestinationProvider GetProvider(NotificationDestinationProvider provider)
    {
        if (providerMap.TryGetValue(provider, out var destinationProvider))
        {
            return destinationProvider;
        }

        throw new InvalidOperationException(responseLocalizer["NotificationProviderInvalid"].Value);
    }
}
