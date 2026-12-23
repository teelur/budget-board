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

    public async Task CheckAsync(
        Guid userId,
        CancellationToken cancellationToken
    )
    {
        var currentVersion = configuration.GetValue<string>("APP_VERSION")?.Trim();
        if (
            configuration.GetValue<bool>("DISABLE_UPDATE_CHECK")
            || string.IsNullOrWhiteSpace(currentVersion)
            || currentVersion.Length > 128
        )
            return;

        var channel =
            StableVersion.IsMatch(currentVersion) ? AppUpdateChannels.Stable
            : DevVersion.IsMatch(currentVersion) ? AppUpdateChannels.Dev
            : null;
        if (
            channel is null
            || !await dispatcher.HasEnabledDeliveryAsync(
                userId,
                NotificationEventTypes.AppUpdateAvailable
            )
        )
            return;

        var update = await updates.GetLatestAsync(channel, cancellationToken);
        if (
            update is null
            || update.Channel != channel
            || update.LatestVersion.Length > 128
            || !IsNewer(channel, currentVersion, update.LatestVersion)
            || !Uri.TryCreate(update.Url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            || !uri.AbsolutePath.StartsWith("/teelur/budget-board/", StringComparison.Ordinal)
        )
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
