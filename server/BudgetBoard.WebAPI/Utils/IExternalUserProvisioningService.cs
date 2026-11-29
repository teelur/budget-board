using System.Security.Claims;

namespace BudgetBoard.Utils
{
    public sealed record ExternalUserProvisioningResult(
        bool Succeeded,
        bool RequiresUsername,
        string? ProvisioningToken = null,
        string? SuggestedRecoveryEmail = null,
        string? ErrorCode = null,
        bool EmailConfirmationRequired = false
    )
    {
        public static ExternalUserProvisioningResult Success(
            bool emailConfirmationRequired = false
        ) => new(true, false, EmailConfirmationRequired: emailConfirmationRequired);

        public static ExternalUserProvisioningResult RequiresUsernameSelection(
            string provisioningToken,
            string? suggestedRecoveryEmail
        ) => new(false, true, provisioningToken, suggestedRecoveryEmail);

        public static ExternalUserProvisioningResult Failed(string? errorCode = null) =>
            new(false, false, ErrorCode: errorCode);
    }

    public interface IExternalUserProvisioningService
    {
        /// <summary>
        /// Ensures a local ApplicationUser exists for the external identity, associates the external login,
        /// and signs the user into the application cookie.
        /// Returns a result describing success or the need for local username onboarding.
        /// </summary>
        Task<ExternalUserProvisioningResult> ProvisionExternalUserAsync(
            ClaimsPrincipal principal,
            HttpContext httpContext,
            string schemeName,
            bool isPersistent = false
        );

        Task<ExternalUserProvisioningResult> CompleteExternalUserProvisioningAsync(
            string provisioningToken,
            string username,
            string? recoveryEmail,
            HttpContext httpContext
        );
    }
}
