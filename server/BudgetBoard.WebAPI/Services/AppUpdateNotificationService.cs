using System.Text.RegularExpressions;
using BudgetBoard.Database.Data;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Resources;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.WebAPI.Services;

public sealed class AppUpdateNotificationService(
    UserDataContext context,
    IAppUpdateService updates,
    INotificationDispatcher dispatcher,
    IConfiguration configuration,
    InboxNotificationBroadcaster broadcaster,
    IStringLocalizer<ApiResponseStrings> localizer
) : IAppUpdateNotificationService
{
    private static readonly Regex StableVersion = new(
        @"^v?\d+\.\d+\.\d+$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );
    private static readonly Regex DevVersion = new(
        @"^sha-[0-9a-f]{7,40}$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );
    private static readonly Regex MessageVersion = new(
        @"v?\d+\.\d+\.\d+|sha-[0-9a-f]{7,40}",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase
    );

    public async Task CheckAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        if (!await IsSuperuserAsync(userId, cancellationToken))
        {
            await RemoveAllInboxEntriesAsync(userId, cancellationToken);
            return;
        }

        var currentVersion = configuration.GetValue<string>("APP_VERSION")?.Trim();
        if (string.IsNullOrWhiteSpace(currentVersion) || currentVersion.Length > 128)
            return;

        var channel =
            StableVersion.IsMatch(currentVersion) ? AppUpdateChannels.Stable
            : DevVersion.IsMatch(currentVersion) ? AppUpdateChannels.Dev
            : null;
        if (channel is null)
            return;

        // Installed versions are removed first, since this does not depend on GitHub.
        var hasInboxEntries = await RemoveInboxEntriesAsync(
            userId,
            version => IsInstalled(channel, currentVersion, version),
            cancellationToken
        );
        if (configuration.GetValue<bool>("DISABLE_UPDATE_CHECK"))
            return;

        var canDeliver = await dispatcher.HasEnabledDeliveryAsync(
            userId,
            NotificationEventTypes.AppUpdateAvailable
        );
        if (!canDeliver && !hasInboxEntries)
            return;

        var update = await updates.GetLatestAsync(channel, cancellationToken);
        if (
            update is null
            || update.Channel != channel
            || update.LatestVersion.Length > 128
            || !Uri.TryCreate(update.Url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith("/teelur/budget-board/", StringComparison.Ordinal)
        )
            return;

        var isNewer = IsNewer(channel, currentVersion, update.LatestVersion);
        await RemoveInboxEntriesAsync(
            userId,
            entryVersion =>
                !isNewer
                || !string.Equals(
                    entryVersion,
                    update.LatestVersion,
                    StringComparison.OrdinalIgnoreCase
                ),
            cancellationToken
        );
        if (!isNewer || !canDeliver)
            return;

        var version = update.LatestVersion.ToLowerInvariant();
        var changed = await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "AppUpdateNotificationState" ("UserID", "Channel", "LatestVersion")
            VALUES ({userId}, {channel}, {version})
            ON CONFLICT ("UserID", "Channel") DO UPDATE
            SET "LatestVersion" = excluded."LatestVersion"
            WHERE "AppUpdateNotificationState"."LatestVersion" <> excluded."LatestVersion"
            """,
            cancellationToken
        );
        if (changed == 0)
            return;

        var delivered = await dispatcher.TryDispatchAsync(
            new NotificationEvent(
                userId,
                NotificationEventTypes.AppUpdateAvailable,
                localizer["NotificationAppUpdateAvailable", update.LatestVersion, update.Url].Value,
                Link: update.Url
            )
        );
        if (!delivered)
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                DELETE FROM "AppUpdateNotificationState"
                WHERE "UserID" = {userId}
                  AND "Channel" = {channel}
                  AND "LatestVersion" = {version}
                """,
                cancellationToken
            );
        }
    }

    private Task<bool> IsSuperuserAsync(Guid userId, CancellationToken cancellationToken) =>
        context
            .UserRoles.Where(userRole => userRole.UserId == userId)
            .Join(
                context.Roles,
                userRole => userRole.RoleId,
                role => role.Id,
                (_, role) => role.Name
            )
            .AnyAsync(name => name == SuperuserConstants.RoleName, cancellationToken);

    private async Task RemoveAllInboxEntriesAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var deleted = await context
            .InboxNotifications.Where(item =>
                item.UserID == userId
                && item.Type == NotificationEventTypes.AppUpdateAvailable
            )
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted > 0)
            broadcaster.Publish(userId);
    }

    /// <summary>
    /// Deletes the user's update entries whose version is outdated.
    /// </summary>
    /// <returns>True if any update entries remain.</returns>
    private async Task<bool> RemoveInboxEntriesAsync(
        Guid userId,
        Func<string, bool> isOutdated,
        CancellationToken cancellationToken
    )
    {
        var entries = await context
            .InboxNotifications.Where(item =>
                item.UserID == userId
                && item.Type == NotificationEventTypes.AppUpdateAvailable
            )
            .Select(item => new { item.ID, item.Message })
            .ToListAsync(cancellationToken);
        // The version is the first one in the message, whichever language it was written in.
        var outdatedIds = entries
            .Where(entry =>
                MessageVersion.Match(entry.Message) is { Success: true } match
                && isOutdated(match.Value)
            )
            .Select(entry => entry.ID)
            .ToList();
        if (outdatedIds.Count > 0)
        {
            await context
                .InboxNotifications.Where(item => outdatedIds.Contains(item.ID))
                .ExecuteDeleteAsync(cancellationToken);
            broadcaster.Publish(userId);
        }

        return entries.Count > outdatedIds.Count;
    }

    private static bool IsInstalled(string channel, string current, string version) =>
        channel == AppUpdateChannels.Dev
            ? DevVersion.IsMatch(version)
                && version[4..].StartsWith(current[4..], StringComparison.OrdinalIgnoreCase)
            : StableVersion.IsMatch(version) && !IsNewer(channel, current, version);

    private static bool IsNewer(string channel, string current, string latest)
    {
        if (channel == AppUpdateChannels.Dev)
            return DevVersion.IsMatch(latest)
                && !latest[4..].StartsWith(current[4..], StringComparison.OrdinalIgnoreCase);

        return StableVersion.IsMatch(latest)
            && Version.TryParse(current.TrimStart('v', 'V'), out var currentVersion)
            && Version.TryParse(latest.TrimStart('v', 'V'), out var latestVersion)
            && latestVersion > currentVersion;
    }
}
