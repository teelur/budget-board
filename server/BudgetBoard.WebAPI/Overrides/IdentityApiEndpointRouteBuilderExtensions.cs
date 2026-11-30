// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using BudgetBoard.Database.Models;
using BudgetBoard.Overrides;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Models;
using BudgetBoard.Utils;
using BudgetBoard.WebAPI.Models;
using BudgetBoard.WebAPI.Overrides;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace Microsoft.AspNetCore.Routing;

/// <summary>
/// Provides extension methods for <see cref="IEndpointRouteBuilder"/> to add identity endpoints.
/// </summary>
public static class IdentityApiEndpointRouteBuilderExtensions
{
    // Validate supplied email addresses using the same DataAnnotations rule as Identity.
    private static readonly EmailAddressAttribute _emailAddressAttribute = new();

    /// <summary>
    /// Add endpoints for registering, logging in, and logging out using ASP.NET Core Identity.
    /// </summary>
    /// <typeparam name="TUser">The type describing the user. This should match the generic parameter in <see cref="UserManager{TUser}"/>.</typeparam>
    /// <param name="endpoints">
    /// The <see cref="IEndpointRouteBuilder"/> to add the identity endpoints to.
    /// Call <see cref="EndpointRouteBuilderExtensions.MapGroup(IEndpointRouteBuilder, string)"/> to add a prefix to all the endpoints.
    /// </param>
    /// <returns>An <see cref="IEndpointConventionBuilder"/> to further customize the added endpoints.</returns>
    public static IEndpointConventionBuilder MyMapIdentityApi<TUser>(
        this IEndpointRouteBuilder endpoints,
        IdentityApiEndpointRouteBuilderOptions configureOptions
    )
        where TUser : class, new()
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var timeProvider = endpoints.ServiceProvider.GetRequiredService<TimeProvider>();
        var bearerTokenOptions = endpoints.ServiceProvider.GetRequiredService<
            IOptionsMonitor<BearerTokenOptions>
        >();
        var emailSender = endpoints.ServiceProvider.GetRequiredService<IEmailSender<TUser>>();
        var linkGenerator = endpoints.ServiceProvider.GetRequiredService<LinkGenerator>();
        var localizer = endpoints.ServiceProvider.GetRequiredService<
            IStringLocalizer<ApiResponseStrings>
        >();
        var logLocalizer = endpoints.ServiceProvider.GetRequiredService<
            IStringLocalizer<ApiLogStrings>
        >();

        // We'll figure out a unique endpoint name based on the final route pattern during endpoint generation.
        string? confirmEmailEndpointName = null;

        var routeGroup = endpoints.MapGroup("/api");
        routeGroup.RequireRateLimiting("auth");

        if (!configureOptions.ExcludeRegisterPost)
        {
            // NOTE: We cannot inject UserManager<TUser> directly because the TUser generic parameter is currently unsupported by RDG.
            // https://github.com/dotnet/aspnetcore/issues/47338
            routeGroup.MapPost(
                "/register",
                async Task<Results<Ok<RegisterResponse>, ValidationProblem>> (
                    [FromBody] LocalRegisterRequest registration,
                    HttpContext context,
                    [FromServices] IServiceProvider sp
                ) =>
                {
                    var userManager = sp.GetRequiredService<UserManager<TUser>>();
                    var configuration = sp.GetRequiredService<IConfiguration>();
                    var smtpConfigured =
                        !string.IsNullOrWhiteSpace(configuration["EMAIL_SENDER"])
                        && !string.IsNullOrWhiteSpace(configuration["EMAIL_SMTP_HOST"]);

                    if (!userManager.SupportsUserEmail)
                    {
                        throw new NotSupportedException(
                            $"{nameof(MyMapIdentityApi)} requires a user store with email support."
                        );
                    }

                    var userStore = sp.GetRequiredService<IUserStore<TUser>>();
                    var emailStore = (IUserEmailStore<TUser>)userStore;
                    var email = registration.Email?.Trim();
                    if (string.IsNullOrWhiteSpace(email))
                    {
                        email = null;
                    }
                    var username = registration.Username?.Trim();

                    if (string.IsNullOrWhiteSpace(username))
                    {
                        return CreateValidationProblem(
                            "UsernameRequired",
                            localizer["UsernameRequired"].Value
                        );
                    }

                    if (!string.IsNullOrEmpty(email) && !_emailAddressAttribute.IsValid(email))
                    {
                        return CreateValidationProblem(
                            IdentityResult.Failed(userManager.ErrorDescriber.InvalidEmail(email))
                        );
                    }

                    var superuserService = sp.GetRequiredService<ISuperuserService>();
                    TUser? userForConfirmation = null;
                    RegisterResponse? registrationResponse = null;
                    Func<Task<Results<Ok<RegisterResponse>, ValidationProblem>>> registerOperation =
                        async () =>
                        {
                            var user = new TUser();
                            await userStore.SetUserNameAsync(user, username, CancellationToken.None);
                            await emailStore.SetEmailAsync(user, email, CancellationToken.None);
                            var result = await userManager.CreateAsync(user, registration.Password);

                            if (!result.Succeeded)
                            {
                                return CreateValidationProblem(result);
                            }

                            // New users get the default dashboard widget layout.
                            if (user is ApplicationUser appUser)
                            {
                                var widgetSettingsService =
                                    sp.GetRequiredService<IWidgetSettingsService>();
                                var logger = sp.GetRequiredService<ILoggerFactory>()
                                    .CreateLogger("IdentityApiEndpointRouteBuilderExtensions");

                                try
                                {
                                    foreach (var layout in WidgetSettingsHelpers.DefaultLayouts)
                                    {
                                        await widgetSettingsService.CreateWidgetSettingsAsync(
                                            appUser.Id,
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
                                catch (Exception ex)
                                {
                                    logger.LogError(
                                        ex,
                                        "{LogMessage}",
                                        logLocalizer[
                                            "LocalRegistrationDefaultWidgetSeedingFailedLog",
                                            appUser.Id,
                                            ex.Message
                                        ]
                                    );

                                    // Best-effort rollback to avoid partially initialized accounts.
                                    var deleteResult = await userManager.DeleteAsync(user);
                                    if (!deleteResult.Succeeded)
                                    {
                                        logger.LogError(
                                            "{LogMessage}",
                                            logLocalizer[
                                                "LocalRegistrationUserRollbackFailedLog",
                                                appUser.Id,
                                                string.Join(
                                                    ", ",
                                                    deleteResult.Errors.Select(e => e.Description)
                                                )
                                            ]
                                        );
                                    }

                                    return CreateValidationProblem(
                                        IdentityResult.Failed(
                                            new IdentityError
                                            {
                                                Code = "DefaultWidgetSeedingFailed",
                                                Description = localizer[
                                                    "DefaultWidgetSeedingFailedError"
                                                ],
                                            }
                                        )
                                    );
                                }
                            }

                            // Add local login provider
                            var userId = await userManager.GetUserIdAsync(user);
                            var loginInfo = new UserLoginInfo(
                                IdentityApiEndpointRouteBuilderConstants.LocalLoginProvider,
                                userId,
                                localizer["LocalAccountProviderName"]
                            );
                            var addLoginResult = await userManager.AddLoginAsync(user, loginInfo);
                            if (!addLoginResult.Succeeded)
                            {
                                // I don't think we need to block login here. It'll just retry the next time they try to login.
                                var logger = sp.GetRequiredService<ILoggerFactory>()
                                    .CreateLogger("IdentityApiEndpointRouteBuilderExtensions");
                                logger.LogWarning(
                                    "Failed to add login to user {UserId}: {Errors}",
                                    userId,
                                    string.Join(", ", addLoginResult.Errors.Select(e => e.Description))
                                );
                            }

                            if (user is ApplicationUser applicationUserForBootstrap)
                            {
                                await superuserService.EnsureFirstUserSuperuserAsync(
                                    applicationUserForBootstrap,
                                    context.RequestAborted
                                );
                            }

                            userForConfirmation = user;
                            registrationResponse = new RegisterResponse
                            {
                                EmailConfirmationRequired = userManager
                                    .Options.SignIn.RequireConfirmedEmail
                                    || (!string.IsNullOrEmpty(email) && smtpConfigured),
                            };
                            return TypedResults.Ok(registrationResponse);
                        };

                    Results<Ok<RegisterResponse>, ValidationProblem> registrationResult;
                    try
                    {
                        registrationResult =
                            await superuserService.ExecuteFirstUserBootstrapAsync(
                                registerOperation,
                                context.RequestAborted
                            );
                    }
                    catch (DbUpdateException exception)
                        when (IdentityEmailUniqueness.IsDuplicateEmailViolation(exception))
                    {
                        return CreateValidationProblem(
                            IdentityResult.Failed(
                                userManager.ErrorDescriber.DuplicateEmail(email ?? string.Empty)
                            )
                        );
                    }

                    if (
                        userForConfirmation is not null
                        && !string.IsNullOrEmpty(email)
                        && smtpConfigured
                    )
                    {
                        var logger = sp.GetRequiredService<ILoggerFactory>()
                            .CreateLogger("IdentityApiEndpointRouteBuilderExtensions");
                        var sendStartedAt = Stopwatch.GetTimestamp();
                        var emailSendTimeout = TimeSpan.FromSeconds(3);
                        try
                        {
                            var sendTask = SendConfirmationEmailAsync(
                                userForConfirmation,
                                userManager,
                                context,
                                email
                            );
                            try
                            {
                                await sendTask.WaitAsync(emailSendTimeout);
                            }
                            catch (TimeoutException)
                            {
                                if (!sendTask.IsCompleted)
                                {
                                    logger.LogWarning(
                                        "{LogMessage}",
                                        logLocalizer[
                                            "LocalRegistrationConfirmationEmailPendingLog",
                                            (int)emailSendTimeout.TotalMilliseconds
                                        ]
                                    );
                                }

                                await sendTask;
                            }

                            if (registrationResponse is not null)
                            {
                                registrationResponse.EmailConfirmationSent = true;
                            }
                        }
                        catch (Exception exception)
                        {
                            logger.LogWarning(
                                "{LogMessage}",
                                logLocalizer[
                                    "LocalRegistrationConfirmationEmailFailedLog",
                                    Stopwatch.GetElapsedTime(sendStartedAt).TotalMilliseconds,
                                    exception.GetType().Name,
                                    exception.GetBaseException().Message.ReplaceLineEndings(" ")
                                ]
                            );
                        }
                    }

                    return registrationResult;
                }
            );
        }
        else
        {
            // If registration is disabled, we need to return a 404 for the /register endpoint.
            routeGroup.MapPost(
                "/register",
                () => TypedResults.NotFound(localizer["RegistrationDisabledError"].Value)
            );
        }

        if (!configureOptions.ExcludeLoginPost)
        {
            _ = routeGroup.MapPost(
                "/login",
                async Task<
                    Results<Ok<AccessTokenResponse>, Ok<string>, EmptyHttpResult, ProblemHttpResult>
                > (
                    [FromBody] LocalLoginRequest login,
                    [FromQuery] bool? rememberMe,
                    [FromServices] IServiceProvider sp
                ) =>
                {
                    var signInManager = sp.GetRequiredService<SignInManager<TUser>>();
                    var userManager = signInManager.UserManager;

                    var isPersistent = rememberMe ?? false;
                    var username = login.Username?.Trim();
                    var user = string.IsNullOrWhiteSpace(username)
                        ? null
                        : await userManager.FindByNameAsync(username);
                    if (user != null)
                    {
                        if (user is ApplicationUser { IsDisabled: true })
                        {
                            return TypedResults.Problem(
                                "InvalidUsernameOrPasswordError",
                                statusCode: StatusCodes.Status401Unauthorized
                            );
                        }

                        // Check lockout BEFORE password verification to prevent infinite attempts on locked accounts
                        if (await userManager.IsLockedOutAsync(user))
                        {
                            return TypedResults.Problem(
                                "InvalidUsernameOrPasswordError",
                                statusCode: StatusCodes.Status401Unauthorized
                            );
                        }

                        var isPasswordCorrect = await userManager.CheckPasswordAsync(
                            user,
                            login.Password
                        );

                        if (!isPasswordCorrect)
                        {
                            // Increment failed login attempts for lockout
                            await userManager.AccessFailedAsync(user);

                            if (await userManager.IsLockedOutAsync(user))
                            {
                                var email = await userManager.GetEmailAsync(user);
                                var basicEmailSender = sp.GetService<IEmailSender>();
                                if (!string.IsNullOrWhiteSpace(email) && basicEmailSender is not null)
                                {
                                    var logger = sp.GetRequiredService<ILoggerFactory>()
                                        .CreateLogger("IdentityApiEndpointRouteBuilderExtensions");
                                    var userId = await userManager.GetUserIdAsync(user);
                                    var sendStartedAt = Stopwatch.GetTimestamp();
                                    try
                                    {
                                        await basicEmailSender
                                            .SendEmailAsync(
                                                email,
                                                localizer["AccountLockedOutEmailSubject"].Value,
                                                localizer["AccountLockedOutEmailBody"].Value
                                            )
                                            .WaitAsync(TimeSpan.FromSeconds(3));
                                    }
                                    catch (Exception exception)
                                    {
                                        logger.LogWarning(
                                            "Failed to send account lockout email for user {UserId} after {ElapsedMilliseconds} ms due to {ExceptionType}.",
                                            userId,
                                            Stopwatch.GetElapsedTime(sendStartedAt)
                                                .TotalMilliseconds,
                                            exception.GetType().Name
                                        );
                                    }
                                }
                            }

                            return TypedResults.Problem(
                                "InvalidUsernameOrPasswordError",
                                statusCode: StatusCodes.Status401Unauthorized
                            );
                        }
                    }

                    // Proceed with normal sign-in flow.
                    if (user is null)
                    {
                        return TypedResults.Problem(
                            "InvalidUsernameOrPasswordError",
                            statusCode: StatusCodes.Status401Unauthorized
                        );
                    }

                    var result = await signInManager.PasswordSignInAsync(
                        user,
                        login.Password,
                        isPersistent,
                        lockoutOnFailure: true
                    );

                    if (result.RequiresTwoFactor)
                    {
                        if (!string.IsNullOrEmpty(login.TwoFactorCode))
                        {
                            result = await signInManager.TwoFactorAuthenticatorSignInAsync(
                                login.TwoFactorCode,
                                isPersistent,
                                rememberClient: isPersistent
                            );
                        }
                        else if (!string.IsNullOrEmpty(login.TwoFactorRecoveryCode))
                        {
                            result = await signInManager.TwoFactorRecoveryCodeSignInAsync(
                                login.TwoFactorRecoveryCode
                            );
                        }
                        else
                        {
                            return TypedResults.Ok(result.ToString());
                        }
                    }

                    if (!result.Succeeded)
                    {
                        // If we get here and user doesn't exist, return generic error
                        return TypedResults.Problem(
                            "InvalidUsernameOrPasswordError",
                            statusCode: StatusCodes.Status401Unauthorized
                        );
                    }

                    // Add local login provider for existing users who don't have it
                    // (user was already fetched earlier in this flow)
                    if (user is not null)
                    {
                        var logins = await userManager.GetLoginsAsync(user);
                        var hasLocalProvider = logins.Any(l =>
                            l.LoginProvider
                            == IdentityApiEndpointRouteBuilderConstants.LocalLoginProvider
                        );

                        if (!hasLocalProvider)
                        {
                            var logger = sp.GetRequiredService<ILoggerFactory>()
                                .CreateLogger("IdentityApiEndpointRouteBuilderExtensions");

                            var userId = await userManager.GetUserIdAsync(user);
                            logger.LogInformation("Adding local login for user {UserId}", userId);

                            var loginInfo = new UserLoginInfo(
                                IdentityApiEndpointRouteBuilderConstants.LocalLoginProvider,
                                userId,
                                localizer["LocalAccountProviderName"].Value
                            );
                            var addLoginResult = await userManager.AddLoginAsync(user, loginInfo);
                            if (!addLoginResult.Succeeded)
                            {
                                logger.LogWarning(
                                    "Failed to add login to user {UserId}: {Errors}",
                                    userId,
                                    string.Join(
                                        ", ",
                                        addLoginResult.Errors.Select(e => e.Description)
                                    )
                                );
                            }
                        }
                    }

                    // The signInManager already produced the needed response in the form of a cookie or bearer token.
                    return TypedResults.Empty;
                }
            );
        }

        if (!configureOptions.ExcludeLogoutPost)
        {
            routeGroup
                .MapPost(
                    "/logout",
                    async Task<Ok> ([FromServices] IServiceProvider sp) =>
                    {
                        var signInManager = sp.GetRequiredService<SignInManager<TUser>>();
                        await signInManager.SignOutAsync();
                        return TypedResults.Ok();
                    }
                )
                .RequireAuthorization();
        }

        if (!configureOptions.ExcludeIsAuthenticatedGet)
        {
            routeGroup.MapGet(
                "/isAuthenticated",
                Ok<IsAuthenticatedResponse> (
                    [FromServices] IServiceProvider sp,
                    HttpContext context
                ) =>
                {
                    // Check if the user is authenticated by checking the cookie.

                    var isAuthenticated = context.User?.Identity?.IsAuthenticated ?? false;
                    return TypedResults.Ok(
                        new IsAuthenticatedResponse
                        {
                            IsAuthenticated = isAuthenticated,
                            EmailRecoveryEnabled =
                                !configureOptions.ExcludeForgotPasswordPost
                                && !configureOptions.ExcludeResetPasswordPost,
                        }
                    );
                }
            );
        }

        // TODO: This might not be needed anymore.
        if (!configureOptions.ExcludeRefreshPost)
        {
            routeGroup.MapPost(
                "/refresh",
                async Task<
                    Results<
                        Ok<AccessTokenResponse>,
                        UnauthorizedHttpResult,
                        SignInHttpResult,
                        ChallengeHttpResult
                    >
                > ([FromBody] RefreshRequest refreshRequest, [FromServices] IServiceProvider sp) =>
                {
                    var signInManager = sp.GetRequiredService<SignInManager<TUser>>();
                    var refreshTokenProtector = bearerTokenOptions
                        .Get(IdentityConstants.BearerScheme)
                        .RefreshTokenProtector;
                    var refreshTicket = refreshTokenProtector.Unprotect(
                        refreshRequest.RefreshToken
                    );

                    // Reject the /refresh attempt with a 401 if the token expired or the security stamp validation fails
                    if (
                        refreshTicket?.Properties?.ExpiresUtc is not { } expiresUtc
                        || timeProvider.GetUtcNow() >= expiresUtc
                        || await signInManager.ValidateSecurityStampAsync(refreshTicket.Principal)
                            is not TUser user
                    )
                    {
                        return TypedResults.Challenge();
                    }

                    var newPrincipal = await signInManager.CreateUserPrincipalAsync(user);
                    return TypedResults.SignIn(
                        newPrincipal,
                        authenticationScheme: IdentityConstants.BearerScheme
                    );
                }
            );
        }

        if (!configureOptions.ExcludeConfirmEmailGet)
        {
            routeGroup
                .MapGet(
                    "/confirmEmail",
                    async Task<
                        Results<ContentHttpResult, UnauthorizedHttpResult, ValidationProblem>
                    > (
                        [FromQuery] string userId,
                        [FromQuery] string code,
                        [FromQuery] string? changedEmail,
                        [FromServices] IServiceProvider sp,
                        CancellationToken cancellationToken
                    ) =>
                    {
                        var userManager = sp.GetRequiredService<UserManager<TUser>>();
                        if (await userManager.FindByIdAsync(userId) is not { } user)
                        {
                            // We could respond with a 404 instead of a 401 like Identity UI, but that feels like unnecessary information.
                            return TypedResults.Unauthorized();
                        }

                        try
                        {
                            code = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
                        }
                        catch (FormatException)
                        {
                            return TypedResults.Unauthorized();
                        }

                        IdentityResult result;

                        if (string.IsNullOrEmpty(changedEmail))
                        {
                            result = await userManager.ConfirmEmailAsync(user, code);
                        }
                        else
                        {
                            var superuserService = sp.GetRequiredService<ISuperuserService>();
                            try
                            {
                                result = await superuserService.ExecuteWithUserIdentityLockAsync(
                                    () =>
                                        userManager.ChangeEmailAsync(user, changedEmail, code),
                                    cancellationToken
                                );
                            }
                            catch (DbUpdateException exception)
                                when (
                                    IdentityEmailUniqueness.IsDuplicateEmailViolation(exception)
                                )
                            {
                                return CreateValidationProblem(
                                    IdentityResult.Failed(
                                        userManager.ErrorDescriber.DuplicateEmail(changedEmail)
                                    )
                                );
                            }
                        }

                        if (!result.Succeeded)
                        {
                            return TypedResults.Unauthorized();
                        }

                        return TypedResults.Text("Thank you for confirming your email.");
                    }
                )
                .Add(endpointBuilder =>
                {
                    var finalPattern = ((RouteEndpointBuilder)endpointBuilder).RoutePattern.RawText;
                    confirmEmailEndpointName = $"{nameof(MyMapIdentityApi)}-{finalPattern}";
                    endpointBuilder.Metadata.Add(
                        new EndpointNameMetadata(confirmEmailEndpointName)
                    );
                });
        }

        if (!configureOptions.ExcludeResendConfirmationEmailPost)
        {
            routeGroup.MapPost(
                "/resendConfirmationEmail",
                async Task<Ok> (
                    [FromBody] UsernameResendConfirmationRequest resendRequest,
                    HttpContext context,
                    [FromServices] IServiceProvider sp
                ) =>
                {
                    var userManager = sp.GetRequiredService<UserManager<TUser>>();
                    var username = resendRequest.Username?.Trim();
                    if (!string.IsNullOrWhiteSpace(username))
                    {
                        var user = await userManager.FindByNameAsync(username);
                        if (user is not null)
                        {
                            var email = await userManager.GetEmailAsync(user);
                            if (
                                !string.IsNullOrWhiteSpace(email)
                                && !await userManager.IsEmailConfirmedAsync(user)
                            )
                            {
                                await SendConfirmationEmailAsync(
                                    user,
                                    userManager,
                                    context,
                                    email
                                );
                            }
                        }
                    }

                    return TypedResults.Ok();
                }
            );
        }

        if (!configureOptions.ExcludeForgotPasswordPost)
        {
            routeGroup.MapPost(
                "/forgotPassword",
                async Task<Results<Ok, ValidationProblem, ProblemHttpResult>> (
                    [FromBody] ForgotPasswordRequest resetRequest,
                    [FromServices] IServiceProvider sp
                ) =>
                {
                    var configuration = sp.GetRequiredService<IConfiguration>();
                    if (
                        string.IsNullOrWhiteSpace(configuration["EMAIL_SENDER"])
                        || string.IsNullOrWhiteSpace(configuration["EMAIL_SMTP_HOST"])
                    )
                    {
                        return TypedResults.Problem(
                            "AdministratorResetRequired",
                            statusCode: StatusCodes.Status409Conflict
                        );
                    }

                    var userManager = sp.GetRequiredService<UserManager<TUser>>();
                    var user = await userManager.FindByEmailAsync(resetRequest.Email);

                    if (user is not null && await userManager.IsEmailConfirmedAsync(user))
                    {
                        var code = await userManager.GeneratePasswordResetTokenAsync(user);
                        code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));

                        await emailSender.SendPasswordResetCodeAsync(
                            user,
                            resetRequest.Email,
                            HtmlEncoder.Default.Encode(code)
                        );
                    }

                    // Don't reveal that the user does not exist or is not confirmed, so don't return a 200 if we would have
                    // returned a 400 for an invalid code given a valid user email.
                    return TypedResults.Ok();
                }
            );
        }

        if (!configureOptions.ExcludeResetPasswordPost)
        {
            routeGroup.MapPost(
                "/resetPassword",
                async Task<Results<Ok, ValidationProblem>> (
                    [FromBody] ResetPasswordRequest resetRequest,
                    [FromServices] IServiceProvider sp
                ) =>
                {
                    var userManager = sp.GetRequiredService<UserManager<TUser>>();

                    var user = await userManager.FindByEmailAsync(resetRequest.Email);

                    if (user is null || !(await userManager.IsEmailConfirmedAsync(user)))
                    {
                        // Don't reveal that the user does not exist or is not confirmed, so don't return a 200 if we would have
                        // returned a 400 for an invalid code given a valid user email.
                        return CreateValidationProblem(
                            IdentityResult.Failed(userManager.ErrorDescriber.InvalidToken())
                        );
                    }

                    IdentityResult result;
                    try
                    {
                        var code = Encoding.UTF8.GetString(
                            WebEncoders.Base64UrlDecode(resetRequest.ResetCode)
                        );
                        result = await userManager.ResetPasswordAsync(
                            user,
                            code,
                            resetRequest.NewPassword
                        );
                    }
                    catch (FormatException)
                    {
                        result = IdentityResult.Failed(userManager.ErrorDescriber.InvalidToken());
                    }

                    if (!result.Succeeded)
                    {
                        return CreateValidationProblem(result);
                    }

                    return TypedResults.Ok();
                }
            );
        }

        if (!configureOptions.ExcludeManageGroup)
        {
            var accountGroup = routeGroup.MapGroup("/manage").RequireAuthorization();

            if (!configureOptions.Exclude2faGet)
            {
                accountGroup.MapGet(
                    "/2fa",
                    async Task<Results<Ok<TwoFactorResponse>, ValidationProblem, NotFound>> (
                        ClaimsPrincipal claimsPrincipal,
                        [FromServices] IServiceProvider sp
                    ) =>
                    {
                        var signInManager = sp.GetRequiredService<SignInManager<TUser>>();
                        var userManager = signInManager.UserManager;
                        if (await userManager.GetUserAsync(claimsPrincipal) is not { } user)
                        {
                            return TypedResults.NotFound();
                        }
                        var key = await userManager.GetAuthenticatorKeyAsync(user);
                        if (string.IsNullOrEmpty(key))
                        {
                            await userManager.ResetAuthenticatorKeyAsync(user);
                            key = await userManager.GetAuthenticatorKeyAsync(user);
                            if (string.IsNullOrEmpty(key))
                            {
                                throw new NotSupportedException(
                                    "The user manager must produce an authenticator key after reset."
                                );
                            }
                        }
                        return TypedResults.Ok(
                            new TwoFactorResponse
                            {
                                SharedKey = key,
                                RecoveryCodesLeft = await userManager.CountRecoveryCodesAsync(user),
                                IsTwoFactorEnabled = await userManager.GetTwoFactorEnabledAsync(
                                    user
                                ),
                                IsMachineRemembered =
                                    await signInManager.IsTwoFactorClientRememberedAsync(user),
                            }
                        );
                    }
                );
            }

            if (!configureOptions.Exclude2faPost)
            {
                accountGroup.MapPost(
                    "/2fa",
                    async Task<Results<Ok<TwoFactorResponse>, ValidationProblem, NotFound>> (
                        ClaimsPrincipal claimsPrincipal,
                        [FromBody] TwoFactorRequest tfaRequest,
                        [FromServices] IServiceProvider sp
                    ) =>
                    {
                        var signInManager = sp.GetRequiredService<SignInManager<TUser>>();
                        var userManager = signInManager.UserManager;
                        if (await userManager.GetUserAsync(claimsPrincipal) is not { } user)
                        {
                            return TypedResults.NotFound();
                        }

                        if (tfaRequest.Enable == true)
                        {
                            if (tfaRequest.ResetSharedKey)
                            {
                                return CreateValidationProblem(
                                    "CannotResetSharedKeyAndEnable",
                                    "Resetting the 2fa shared key must disable 2fa until a 2fa token based on the new shared key is validated."
                                );
                            }
                            else if (string.IsNullOrEmpty(tfaRequest.TwoFactorCode))
                            {
                                return CreateValidationProblem(
                                    "RequiresTwoFactor",
                                    "No 2fa token was provided by the request. A valid 2fa token is required to enable 2fa."
                                );
                            }
                            else if (
                                !await userManager.VerifyTwoFactorTokenAsync(
                                    user,
                                    userManager.Options.Tokens.AuthenticatorTokenProvider,
                                    tfaRequest.TwoFactorCode
                                )
                            )
                            {
                                return CreateValidationProblem(
                                    "InvalidTwoFactorCode",
                                    "The 2fa token provided by the request was invalid. A valid 2fa token is required to enable 2fa."
                                );
                            }

                            await userManager.SetTwoFactorEnabledAsync(user, true);
                        }
                        else if (tfaRequest.Enable == false || tfaRequest.ResetSharedKey)
                        {
                            await userManager.SetTwoFactorEnabledAsync(user, false);
                        }

                        if (tfaRequest.ResetSharedKey)
                        {
                            await userManager.ResetAuthenticatorKeyAsync(user);
                        }

                        string[]? recoveryCodes = null;
                        if (
                            tfaRequest.ResetRecoveryCodes
                            || (
                                tfaRequest.Enable == true
                                && await userManager.CountRecoveryCodesAsync(user) == 0
                            )
                        )
                        {
                            var recoveryCodesEnumerable =
                                await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
                            recoveryCodes = recoveryCodesEnumerable?.ToArray();
                        }

                        if (tfaRequest.ForgetMachine)
                        {
                            await signInManager.ForgetTwoFactorClientAsync();
                        }

                        var key = await userManager.GetAuthenticatorKeyAsync(user);
                        if (string.IsNullOrEmpty(key))
                        {
                            await userManager.ResetAuthenticatorKeyAsync(user);
                            key = await userManager.GetAuthenticatorKeyAsync(user);

                            if (string.IsNullOrEmpty(key))
                            {
                                throw new NotSupportedException(
                                    "The user manager must produce an authenticator key after reset."
                                );
                            }
                        }

                        await signInManager.RefreshSignInAsync(user);

                        return TypedResults.Ok(
                            new TwoFactorResponse
                            {
                                SharedKey = key,
                                RecoveryCodes = recoveryCodes,
                                RecoveryCodesLeft =
                                    recoveryCodes?.Length
                                    ?? await userManager.CountRecoveryCodesAsync(user),
                                IsTwoFactorEnabled = await userManager.GetTwoFactorEnabledAsync(
                                    user
                                ),
                                IsMachineRemembered =
                                    await signInManager.IsTwoFactorClientRememberedAsync(user),
                            }
                        );
                    }
                );
            }

            if (!configureOptions.ExcludegInfoGet)
            {
                accountGroup.MapGet(
                    "/info",
                    async Task<Results<Ok<InfoResponse>, ValidationProblem, NotFound>> (
                        ClaimsPrincipal claimsPrincipal,
                        [FromServices] IServiceProvider sp
                    ) =>
                    {
                        var userManager = sp.GetRequiredService<UserManager<TUser>>();
                        if (await userManager.GetUserAsync(claimsPrincipal) is not { } user)
                        {
                            return TypedResults.NotFound();
                        }

                        return TypedResults.Ok(
                            await CreateInfoResponseAsync(user, userManager, localizer)
                        );
                    }
                );
            }

            if (!configureOptions.ExcludeInfoPost)
            {
                accountGroup.MapPost(
                    "/info",
                    async Task<Results<Ok<InfoResponse>, ValidationProblem, NotFound>> (
                        ClaimsPrincipal claimsPrincipal,
                        [FromBody] InfoRequest infoRequest,
                        HttpContext context,
                        [FromServices] IServiceProvider sp
                    ) =>
                    {
                        var userManager = sp.GetRequiredService<UserManager<TUser>>();
                        if (await userManager.GetUserAsync(claimsPrincipal) is not { } user)
                        {
                            return TypedResults.NotFound();
                        }

                        var mustChangePassword =
                            user is ApplicationUser
                            {
                                MustChangePassword: true
                            };
                        if (mustChangePassword && string.IsNullOrEmpty(infoRequest.NewPassword))
                        {
                            return CreateValidationProblem(
                                "PasswordChangeRequired",
                                localizer["PasswordChangeRequiredForAccount"].Value
                            );
                        }

                        if (mustChangePassword && !string.IsNullOrEmpty(infoRequest.NewEmail))
                        {
                            return CreateValidationProblem(
                                "PasswordChangeRequired",
                                localizer["PasswordChangeRequiredForSettings"].Value
                            );
                        }

                        if (
                            !string.IsNullOrEmpty(infoRequest.NewEmail)
                            && !_emailAddressAttribute.IsValid(infoRequest.NewEmail)
                        )
                        {
                            return CreateValidationProblem(
                                IdentityResult.Failed(
                                    userManager.ErrorDescriber.InvalidEmail(infoRequest.NewEmail)
                                )
                            );
                        }

                        string? emailToConfirm = null;
                        if (!string.IsNullOrEmpty(infoRequest.NewEmail))
                        {
                            var currentEmail = await userManager.GetEmailAsync(user);
                            if (currentEmail != infoRequest.NewEmail)
                            {
                                if (confirmEmailEndpointName is null)
                                {
                                    return CreateValidationProblem(
                                        "EmailConfirmationUnavailable",
                                        localizer["NoEmailConfirmationEndpointError"].Value
                                    );
                                }

                                emailToConfirm = infoRequest.NewEmail;
                            }
                        }

                        if (!string.IsNullOrEmpty(infoRequest.NewPassword))
                        {
                            var hasPassword = await userManager.HasPasswordAsync(user);
                            if (string.IsNullOrEmpty(infoRequest.OldPassword) && hasPassword)
                            {
                                return CreateValidationProblem(
                                    "OldPasswordRequired",
                                    localizer["OldPasswordRequired"].Value
                                );
                            }

                            IdentityResult changePasswordResult;
                            if (!hasPassword)
                            {
                                changePasswordResult = await userManager.AddPasswordAsync(
                                    user,
                                    infoRequest.NewPassword
                                );

                                if (changePasswordResult.Succeeded)
                                {
                                    var userId = await userManager.GetUserIdAsync(user);
                                    var loginInfo = new UserLoginInfo(
                                        IdentityApiEndpointRouteBuilderConstants.LocalLoginProvider,
                                        userId,
                                        localizer["LocalAccountProviderName"].Value
                                    );
                                    await userManager.AddLoginAsync(user, loginInfo);
                                }
                            }
                            else
                            {
                                changePasswordResult = await userManager.ChangePasswordAsync(
                                    user,
                                    infoRequest.OldPassword ?? string.Empty,
                                    infoRequest.NewPassword
                                );
                            }

                            if (!changePasswordResult.Succeeded)
                            {
                                return CreateValidationProblem(changePasswordResult);
                            }

                            if (user is ApplicationUser applicationUser)
                            {
                                applicationUser.MustChangePassword = false;
                                var updateResult = await userManager.UpdateAsync(user);
                                if (!updateResult.Succeeded)
                                {
                                    return CreateValidationProblem(updateResult);
                                }

                                await sp.GetRequiredService<SignInManager<TUser>>()
                                    .RefreshSignInAsync(user);
                            }
                        }

                        if (emailToConfirm is not null)
                        {
                            await SendConfirmationEmailAsync(
                                user,
                                userManager,
                                context,
                                emailToConfirm,
                                isChange: true
                            );
                        }

                        return TypedResults.Ok(
                            await CreateInfoResponseAsync(user, userManager, localizer)
                        );
                    }
                );
            }
        }

        async Task SendConfirmationEmailAsync(
            TUser user,
            UserManager<TUser> userManager,
            HttpContext context,
            string email,
            bool isChange = false
        )
        {
            if (confirmEmailEndpointName is null)
            {
                throw new NotSupportedException(localizer["NoEmailConfirmationEndpointError"]);
            }

            var code = isChange
                ? await userManager.GenerateChangeEmailTokenAsync(user, email)
                : await userManager.GenerateEmailConfirmationTokenAsync(user);
            code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));

            var userId = await userManager.GetUserIdAsync(user);
            var routeValues = new RouteValueDictionary() { ["userId"] = userId, ["code"] = code };

            if (isChange)
            {
                // This is validated by the /confirmEmail endpoint on change.
                routeValues.Add("changedEmail", email);
            }

            var confirmEmailUrl =
                linkGenerator.GetUriByName(
                    context,
                    confirmEmailEndpointName,
                    routeValues,
                    Helpers.GetProto(context.Request),
                    Helpers.GetHostString(context.Request)
                )
                ?? throw new NotSupportedException(
                    localizer["EndpointNotFoundError", confirmEmailEndpointName]
                );

            await emailSender.SendConfirmationLinkAsync(
                user,
                email,
                HtmlEncoder.Default.Encode(confirmEmailUrl)
            );
        }

        return new IdentityEndpointsConventionBuilder(routeGroup);
    }

    private static ValidationProblem CreateValidationProblem(
        string errorCode,
        string errorDescription
    ) =>
        TypedResults.ValidationProblem(
            new Dictionary<string, string[]> { { errorCode, [errorDescription] } }
        );

    private static ValidationProblem CreateValidationProblem(IdentityResult result)
    {
        // We expect a single error code and description in the normal case.
        // This could be golfed with GroupBy and ToDictionary, but perf! :P
        Debug.Assert(!result.Succeeded);
        var errorDictionary = new Dictionary<string, string[]>(1);

        foreach (var error in result.Errors)
        {
            string[] newDescriptions;

            if (errorDictionary.TryGetValue(error.Code, out var descriptions))
            {
                newDescriptions = new string[descriptions.Length + 1];
                Array.Copy(descriptions, newDescriptions, descriptions.Length);
                newDescriptions[descriptions.Length] = error.Description;
            }
            else
            {
                newDescriptions = [error.Description];
            }

            errorDictionary[error.Code] = newDescriptions;
        }

        return TypedResults.ValidationProblem(errorDictionary);
    }

    private static async Task<InfoResponse> CreateInfoResponseAsync<TUser>(
        TUser user,
        UserManager<TUser> userManager,
        IStringLocalizer<ApiResponseStrings> localizer
    )
        where TUser : class
    {
        return new()
        {
            Email = await userManager.GetEmailAsync(user) ?? string.Empty,
            IsEmailConfirmed = await userManager.IsEmailConfirmedAsync(user),
        };
    }

    // Wrap RouteGroupBuilder with a non-public type to avoid a potential future behavioral breaking change.
    private sealed class IdentityEndpointsConventionBuilder(RouteGroupBuilder inner)
        : IEndpointConventionBuilder
    {
        private IEndpointConventionBuilder InnerAsConventionBuilder => inner;

        public void Add(Action<EndpointBuilder> convention) =>
            InnerAsConventionBuilder.Add(convention);

        public void Finally(Action<EndpointBuilder> finallyConvention) =>
            InnerAsConventionBuilder.Finally(finallyConvention);
    }

    [AttributeUsage(AttributeTargets.Parameter)]
    private sealed class FromBodyAttribute : Attribute, IFromBodyMetadata { }

    [AttributeUsage(AttributeTargets.Parameter)]
    private sealed class FromServicesAttribute : Attribute, IFromServiceMetadata { }

    [AttributeUsage(AttributeTargets.Parameter)]
    private sealed class FromQueryAttribute : Attribute, IFromQueryMetadata
    {
        public string? Name => null;
    }
}
