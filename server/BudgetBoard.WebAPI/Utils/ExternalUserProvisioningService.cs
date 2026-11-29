using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using BudgetBoard.Database.Models;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.WebAPI.Overrides;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace BudgetBoard.Utils
{
    public class ExternalUserProvisioningService(
        UserManager<ApplicationUser> userManager,
        IConfiguration configuration,
        IWidgetSettingsService widgetSettingsService,
        ISuperuserService superuserService,
        IDataProtectionProvider dataProtectionProvider,
        ILogger<ExternalUserProvisioningService> logger,
        IStringLocalizer<ApiLogStrings> logLocalizer
    ) : IExternalUserProvisioningService
    {
        private static readonly TimeSpan ProvisioningTokenLifetime = TimeSpan.FromMinutes(10);
        private readonly UserManager<ApplicationUser> _userManager =
            userManager ?? throw new ArgumentNullException(nameof(userManager));
        private readonly IConfiguration _configuration =
            configuration ?? throw new ArgumentNullException(nameof(configuration));
        private readonly IWidgetSettingsService _widgetSettingsService =
            widgetSettingsService ?? throw new ArgumentNullException(nameof(widgetSettingsService));
        private readonly ISuperuserService _superuserService =
            superuserService ?? throw new ArgumentNullException(nameof(superuserService));
        private readonly IDataProtector _handoffProtector =
            (dataProtectionProvider ?? throw new ArgumentNullException(nameof(dataProtectionProvider)))
                .CreateProtector("BudgetBoard.OidcUsernameProvisioning.v1");
        private readonly ILogger<ExternalUserProvisioningService> _logger =
            logger ?? throw new ArgumentNullException(nameof(logger));
        private readonly IStringLocalizer<ApiLogStrings> _logLocalizer = logLocalizer;

        public async Task<ExternalUserProvisioningResult> ProvisionExternalUserAsync(
            ClaimsPrincipal principal,
            HttpContext httpContext,
            string schemeName,
            bool isPersistent = false
        )
        {
            ArgumentNullException.ThrowIfNull(principal);
            ArgumentNullException.ThrowIfNull(httpContext);
            ArgumentException.ThrowIfNullOrWhiteSpace(schemeName);

            var providerKey =
                principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? principal.FindFirst("sub")?.Value;
            if (string.IsNullOrWhiteSpace(providerKey))
            {
                _logger.LogWarning(
                    "{LogMessage}",
                    _logLocalizer["OidcSubjectClaimMissingLog"]
                );
                return ExternalUserProvisioningResult.Failed();
            }

            var user = await _userManager.FindByLoginAsync(schemeName, providerKey);
            if (user is not null)
            {
                return await SignInUserAsync(user, httpContext, isPersistent);
            }

            if (_configuration.GetValue<bool>("DISABLE_NEW_USERS"))
            {
                _logger.LogWarning("{LogMessage}", _logLocalizer["NewUserCreationDisabledLog"]);
                return ExternalUserProvisioningResult.Failed();
            }

            var providerEmail =
                principal.FindFirst(ClaimTypes.Email)?.Value ?? principal.FindFirst("email")?.Value;
            if (string.IsNullOrWhiteSpace(providerEmail))
            {
                providerEmail = null;
            }

            var handoff = new ExternalProvisioningHandoff(
                schemeName,
                providerKey,
                isPersistent,
                providerEmail,
                IsProviderEmailVerified(principal),
                DateTimeOffset.UtcNow.Add(ProvisioningTokenLifetime)
            );
            var token = _handoffProtector.Protect(JsonSerializer.Serialize(handoff));

            return ExternalUserProvisioningResult.RequiresUsernameSelection(token, providerEmail);
        }

        public async Task<ExternalUserProvisioningResult> CompleteExternalUserProvisioningAsync(
            string provisioningToken,
            string username,
            string? recoveryEmail,
            HttpContext httpContext
        )
        {
            ArgumentNullException.ThrowIfNull(httpContext);
            if (string.IsNullOrWhiteSpace(provisioningToken))
            {
                return ExternalUserProvisioningResult.Failed();
            }

            ExternalProvisioningHandoff? handoff;
            try
            {
                handoff = JsonSerializer.Deserialize<ExternalProvisioningHandoff>(
                    _handoffProtector.Unprotect(provisioningToken)
                );
            }
            catch (CryptographicException)
            {
                return ExternalUserProvisioningResult.Failed();
            }
            catch (JsonException)
            {
                return ExternalUserProvisioningResult.Failed();
            }

            if (
                handoff is null
                || handoff.ExpiresAt <= DateTimeOffset.UtcNow
                || handoff.SchemeName != IdentityApiEndpointRouteBuilderConstants.OidcLoginProvider
                || string.IsNullOrWhiteSpace(handoff.ProviderKey)
            )
            {
                return ExternalUserProvisioningResult.Failed();
            }

            username = username?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(username))
            {
                return ExternalUserProvisioningResult.Failed("UsernameRequired");
            }

            if (username.Length > 256)
            {
                return ExternalUserProvisioningResult.Failed("UsernameTooLong");
            }

            var allowedUsernameCharacters = _userManager.Options.User.AllowedUserNameCharacters;
            if (
                !string.IsNullOrEmpty(allowedUsernameCharacters)
                && username.Any(character => !allowedUsernameCharacters.Contains(character))
            )
            {
                return ExternalUserProvisioningResult.Failed("InvalidUsername");
            }

            recoveryEmail = string.IsNullOrWhiteSpace(recoveryEmail)
                ? null
                : recoveryEmail.Trim();
            if (
                recoveryEmail is not null
                && !new EmailAddressAttribute().IsValid(recoveryEmail)
            )
            {
                return ExternalUserProvisioningResult.Failed("InvalidRecoveryEmail");
            }

            if (_configuration.GetValue<bool>("DISABLE_NEW_USERS"))
            {
                _logger.LogWarning("{LogMessage}", _logLocalizer["NewUserCreationDisabledLog"]);
                return ExternalUserProvisioningResult.Failed();
            }

            ProvisioningState provisioningState;
            try
            {
                provisioningState = await _superuserService.ExecuteFirstUserBootstrapAsync(
                    async () =>
                    {
                        var existingUser = await _userManager.FindByLoginAsync(
                            handoff.SchemeName,
                            handoff.ProviderKey
                        );
                        if (existingUser is not null)
                        {
                            return ProvisioningState.Succeeded(existingUser);
                        }

                        var user = new ApplicationUser
                        {
                            UserName = username,
                            Email = recoveryEmail,
                            EmailConfirmed =
                                recoveryEmail is not null
                                && handoff.ProviderEmailVerified
                                && string.Equals(
                                    recoveryEmail,
                                    handoff.ProviderEmail,
                                    StringComparison.OrdinalIgnoreCase
                                ),
                        };

                        var createResult = await _userManager.CreateAsync(user);
                        if (!createResult.Succeeded)
                        {
                            _logger.LogWarning(
                                "{LogMessage}",
                                _logLocalizer[
                                    "UserCreationErrorLog",
                                    string.Join(", ", createResult.Errors.Select(error => error.Code))
                                ]
                            );
                            return ProvisioningState.Failed(MapIdentityError(createResult));
                        }

                        try
                        {
                            foreach (var layout in WidgetSettingsHelpers.DefaultLayouts)
                            {
                                await _widgetSettingsService.CreateWidgetSettingsAsync(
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
                        catch (Exception exception)
                        {
                            _logger.LogError(
                                "{LogMessage}",
                                _logLocalizer[
                                    "DefaultWidgetSeedingFailedLog",
                                    user.Id,
                                    exception.Message
                                ]
                            );
                        }

                        var addLoginResult = await _userManager.AddLoginAsync(
                            user,
                            new UserLoginInfo(
                                handoff.SchemeName,
                                handoff.ProviderKey,
                                handoff.SchemeName
                            )
                        );
                        if (!addLoginResult.Succeeded)
                        {
                            var alreadyLinkedUser = await _userManager.FindByLoginAsync(
                                handoff.SchemeName,
                                handoff.ProviderKey
                            );
                            var deleteResult = await _userManager.DeleteAsync(user);
                            if (!deleteResult.Succeeded)
                            {
                                _logger.LogError(
                                    "{LogMessage}",
                                    _logLocalizer[
                                        "OidcProvisioningRollbackFailedLog",
                                        user.Id,
                                        string.Join(
                                            ", ",
                                            deleteResult.Errors.Select(error => error.Code)
                                        )
                                    ]
                                );
                            }

                            return alreadyLinkedUser is not null
                                ? ProvisioningState.Succeeded(alreadyLinkedUser)
                                : ProvisioningState.Failed();
                        }

                        await _superuserService.EnsureFirstUserSuperuserAsync(
                            user,
                            httpContext.RequestAborted
                        );
                        _logger.LogInformation("{LogMessage}", _logLocalizer["UserProvisionedLog"]);
                        return ProvisioningState.Succeeded(user);
                    },
                    httpContext.RequestAborted
                );
            }
            catch (DbUpdateException exception)
                when (IdentityEmailUniqueness.IsDuplicateEmailViolation(exception))
            {
                return ExternalUserProvisioningResult.Failed("RecoveryEmailAlreadyInUse");
            }

            if (provisioningState.User is null)
            {
                return ExternalUserProvisioningResult.Failed(provisioningState.ErrorCode);
            }

            return await SignInUserAsync(
                provisioningState.User,
                httpContext,
                handoff.IsPersistent
            );
        }

        private async Task<ExternalUserProvisioningResult> SignInUserAsync(
            ApplicationUser user,
            HttpContext httpContext,
            bool isPersistent
        )
        {
            if (user.IsDisabled)
            {
                _logger.LogWarning("OIDC login rejected for disabled user {UserId}.", user.Id);
                return ExternalUserProvisioningResult.Failed();
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.UserName ?? string.Empty),
            };
            if (!string.IsNullOrWhiteSpace(user.Email))
            {
                claims.Add(new Claim(ClaimTypes.Email, user.Email));
            }

            var securityStamp = await _userManager.GetSecurityStampAsync(user);
            if (!string.IsNullOrEmpty(securityStamp))
            {
                claims.Add(
                    new Claim(
                        new IdentityOptions().ClaimsIdentity.SecurityStampClaimType,
                        securityStamp
                    )
                );
            }

            claims.AddRange(
                (await _userManager.GetRolesAsync(user)).Select(role => new Claim(
                    ClaimTypes.Role,
                    role
                ))
            );

            var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
            await httpContext.SignInAsync(
                IdentityConstants.ApplicationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = isPersistent }
            );

            return ExternalUserProvisioningResult.Success(
                !string.IsNullOrWhiteSpace(user.Email) && !user.EmailConfirmed
            );
        }

        private static bool IsProviderEmailVerified(ClaimsPrincipal principal) =>
            bool.TryParse(principal.FindFirst("email_verified")?.Value, out var verified)
            && verified;

        private static string? MapIdentityError(IdentityResult result)
        {
            if (result.Errors.Any(error => error.Code == "InvalidUserName"))
            {
                return "InvalidUsername";
            }

            if (result.Errors.Any(error => error.Code == "DuplicateUserName"))
            {
                return "UsernameAlreadyTaken";
            }

            return result.Errors.Any(error => error.Code == "DuplicateEmail")
                ? "RecoveryEmailAlreadyInUse"
                : null;
        }

        private sealed record ExternalProvisioningHandoff(
            string SchemeName,
            string ProviderKey,
            bool IsPersistent,
            string? ProviderEmail,
            bool ProviderEmailVerified,
            DateTimeOffset ExpiresAt
        );

        private sealed record ProvisioningState(ApplicationUser? User, string? ErrorCode)
        {
            public static ProvisioningState Succeeded(ApplicationUser user) => new(user, null);

            public static ProvisioningState Failed(string? errorCode = null) =>
                new(null, errorCode);
        }
    }
}
