using BudgetBoard.Database.Data;
using BudgetBoard.Database.Helpers;
using BudgetBoard.Database.Interfaces;
using BudgetBoard.Database.Models;
using BudgetBoard.Service;
using BudgetBoard.Service.Helpers;
using BudgetBoard.Service.Interfaces;
using BudgetBoard.Service.Resources;
using BudgetBoard.Utils;
using BudgetBoard.WebAPI.Extensions;
using BudgetBoard.WebAPI.Jobs;
using BudgetBoard.WebAPI.Middleware;
using BudgetBoard.WebAPI.Resources;
using BudgetBoard.WebAPI.Services;
using BudgetBoard.WebAPI.Utils;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Npgsql;
using Quartz;
using Serilog;
using System.Threading.RateLimiting;

const string MyAllowSpecificOrigins = "_myAllowSpecificOrigins";
const int ApplicationConnectionPoolSize = 80;
const int OperationLockConnectionPoolSize = 16;
const int MaxConcurrentRequestsPerIp = 32;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

// Setup CORS for the frontend
var clientAddress = builder.Configuration.GetValue<string>("CLIENT_ADDRESS");
if (string.IsNullOrEmpty(clientAddress))
{
    throw new ArgumentNullException(nameof(clientAddress));
}

builder.Services.AddCors(options =>
{
    options.AddPolicy(
        name: MyAllowSpecificOrigins,
        policy =>
        {
            policy.WithOrigins(clientAddress);
            policy.AllowAnyHeader();
            policy.AllowAnyMethod();
            policy.AllowCredentials();
        }
    );
});

// Setup the Db
var postgresHost = builder.Configuration.GetValue<string>("POSTGRES_HOST");
if (string.IsNullOrEmpty(postgresHost))
{
    throw new ArgumentNullException(nameof(postgresHost));
}
var postgresDatabase = builder.Configuration.GetValue<string>("POSTGRES_DATABASE");
if (string.IsNullOrEmpty(postgresDatabase))
{
    throw new ArgumentNullException(nameof(postgresDatabase));
}
var postgresUser = builder.Configuration.GetValue<string>("POSTGRES_USER");
if (string.IsNullOrEmpty(postgresUser))
{
    throw new ArgumentNullException(nameof(postgresUser));
}

var postgresPassword = builder.Configuration.GetValue<string>("POSTGRES_PASSWORD");

var postgresPort = builder.Configuration.GetValue<int?>("POSTGRES_PORT") ?? 5432;

var connectionStringBuilder = new NpgsqlConnectionStringBuilder
{
    Host = postgresHost,
    Port = postgresPort,
    Database = postgresDatabase,
    Username = postgresUser,
};

if (postgresPassword is not null)
{
    connectionStringBuilder.Password = postgresPassword;
}

var applicationConnectionStringBuilder = new NpgsqlConnectionStringBuilder(
    connectionStringBuilder.ConnectionString
)
{
    MaxPoolSize = ApplicationConnectionPoolSize,
};
connectionStringBuilder.ApplicationName = "BudgetBoard operation locks";
connectionStringBuilder.MaxPoolSize = OperationLockConnectionPoolSize;

builder.Services.AddDbContext<UserDataContext>(o =>
    o.UseNpgsql(
            applicationConnectionStringBuilder.ConnectionString,
            npgsqlOptions =>
                npgsqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 3,
                    maxRetryDelay: TimeSpan.FromSeconds(5),
                    errorCodesToAdd: null
                )
        )
        .AddInterceptors(new StringSanitizationInterceptor())
);
builder.Services.AddScoped<DatabaseRestoreSessionInvalidator>();
var defaultBackupDirectory = builder.Environment.IsDevelopment()
    ? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BudgetBoard",
        "backups"
    )
    : DatabaseBackupOptions.DefaultDirectory;
builder.Services.AddSingleton(
    new DatabaseBackupOptions
    {
        DirectoryPath = defaultBackupDirectory,
    }
);
builder.Services.AddSingleton(connectionStringBuilder);
builder.Services.AddSingleton<IDatabaseOperationLock, DatabaseOperationLock>();
builder.Services.AddSingleton<DatabaseBackupCatalogStore>();
builder.Services.AddSingleton<IDatabaseOperationCoordinator, DatabaseOperationCoordinator>();
builder.Services.AddSingleton<IPostgresBackupProcess, PostgresBackupProcess>();
builder.Services.AddSingleton<DatabaseBackupCoordinator>();
builder.Services.AddSingleton<IDatabaseBackupService>(services =>
    services.GetRequiredService<DatabaseBackupCoordinator>()
);
builder.Services.AddHostedService(services =>
    services.GetRequiredService<DatabaseBackupCoordinator>()
);
builder.Services.AddScoped<ILargeObjectStore>(sp => sp.GetRequiredService<UserDataContext>());
builder.Services.AddScoped<DatabaseMigrationRunner>();

builder.Services.AddLocalization();
builder.Services.AddHealthChecks();
builder.Services.AddHttpContextAccessor();

var oidcEnabled = builder.Configuration.GetValue<bool>("OIDC_ENABLED");
var disableLocalAuth = builder.Configuration.GetValue<bool>("DISABLE_LOCAL_AUTH");
var demoModeEnabled = builder.Configuration.GetValue<bool>("DEMO_MODE");

// Validate configuration: if local auth is disabled, OIDC must be enabled
if (disableLocalAuth && !oidcEnabled)
{
    throw new InvalidOperationException(
        "OIDC_ENABLED must be true when DISABLE_LOCAL_AUTH is true. "
            + "Cannot disable local authentication without an alternative authentication method."
    );
}

if (oidcEnabled)
{
    // Validate OIDC configuration is present for token service
    var oidcAuthority = builder.Configuration.GetValue<string>("OIDC_ISSUER");
    var oidcClientId = builder.Configuration.GetValue<string>("OIDC_CLIENT_ID");
    var oidcClientSecret = builder.Configuration.GetValue<string>("OIDC_CLIENT_SECRET");

    var missingConfigs = new List<string>();
    if (string.IsNullOrEmpty(oidcAuthority))
        missingConfigs.Add("OIDC_ISSUER");
    if (string.IsNullOrEmpty(oidcClientId))
        missingConfigs.Add("OIDC_CLIENT_ID");
    if (string.IsNullOrEmpty(oidcClientSecret))
        missingConfigs.Add("OIDC_CLIENT_SECRET");
    if (missingConfigs.Count > 0)
    {
        throw new InvalidOperationException(
            "The following OIDC configuration values are missing or empty: "
                + string.Join(", ", missingConfigs)
        );
    }
}

// Configure Identity with cookie authentication
// Same configuration whether OIDC is enabled or not since frontend handles OIDC flow
builder.Services.AddBudgetBoardAuthentication();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(
        SuperuserConstants.PolicyName,
        policy => policy.RequireRole(SuperuserConstants.RoleName)
    );
});
builder.Services.AddSingleton<PartitionedRateLimiter<HttpContext>>(_ =>
    PartitionedRateLimiter.Create<HttpContext, string>(context =>
        RateLimitPartition.GetConcurrencyLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = MaxConcurrentRequestsPerIp,
                QueueLimit = 0,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            }
        )
    )
);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(
        "auth",
        context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
    );
    options.AddPolicy(
        "superuser-management",
        context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
    );
    options.AddPolicy(
        "database-backup-read",
        context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
    );
    options.AddPolicy(
        "notification-test",
        context =>
            RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
    );
});

// If the user sets the email env variables, then configure confirmation emails, otherwise disable.
var emailSender = builder.Configuration.GetValue<string>("EMAIL_SENDER");

builder
    .Services.AddIdentityCore<ApplicationUser>(opt =>
    {
        opt.Password.RequiredLength = 3;
        opt.Password.RequiredUniqueChars = 0;
        opt.Password.RequireNonAlphanumeric = false;
        opt.Password.RequireDigit = false;
        opt.Password.RequireUppercase = false;
        opt.Password.RequireLowercase = false;

        // The custom validator keeps email addresses unique when supplied while allowing
        // username-only local accounts.
        opt.User.RequireUniqueEmail = false;
        // Email is optional for username-based accounts and is only used for password recovery.
        opt.SignIn.RequireConfirmedEmail = false;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<UserDataContext>()
    .AddUserValidator<OptionalEmailUserValidator>()
    .AddApiEndpoints();

// Configure email sender only when local auth is enabled (for email confirmation)
if (!string.IsNullOrEmpty(emailSender) && !disableLocalAuth)
{
    builder.Services.AddTransient<IEmailSender, EmailSender>();
}

builder.Services.ConfigureOptions<ConfigureJsonOptions>();
builder.Services.AddScoped<DemoModeFilter>();
builder.Services.AddControllers(options => options.Filters.Add<DemoModeFilter>());

//Add support to logging with SERILOG
builder.Host.UseSerilog(
    (context, configuration) => configuration.ReadFrom.Configuration(context.Configuration)
);

builder.Services.AddMemoryCache();
builder.Services.AddDataProtection();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<OutboundTargetAllowlist>(services =>
    OutboundTargetAllowlist.Parse(
        builder.Configuration[OutboundTargetAllowlist.ConfigurationKey],
        services.GetRequiredService<IStringLocalizer<ResponseStrings>>()
    )
);
builder.Services.AddHttpClient(NotificationWebhookSender.ClientName)
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(services =>
        NotificationWebhookSender.CreateNotificationHttpMessageHandler(
            services.GetRequiredService<IStringLocalizer<ResponseStrings>>(),
            services.GetRequiredService<OutboundTargetAllowlist>()
        )
    );
builder.Services.AddHttpClient(NotificationNtfySender.ClientName)
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(services =>
        NotificationWebhookSender.CreateNotificationHttpMessageHandler(
            services.GetRequiredService<IStringLocalizer<ResponseStrings>>(),
            services.GetRequiredService<OutboundTargetAllowlist>()
        )
    );
builder.Services.AddHttpClient(NotificationDiscordSender.ClientName)
    .RemoveAllLoggers()
    .ConfigurePrimaryHttpMessageHandler(services =>
        NotificationWebhookSender.CreateNotificationHttpMessageHandler(
            services.GetRequiredService<IStringLocalizer<ResponseStrings>>(),
            services.GetRequiredService<OutboundTargetAllowlist>()
        )
    );
builder.Services.AddScoped<NotificationWebhookSender>();
builder.Services.AddScoped<INotificationDestinationProvider>(services =>
    services.GetRequiredService<NotificationWebhookSender>()
);
builder.Services.AddScoped<INotificationDestinationProvider, NotificationNtfySender>();
builder.Services.AddScoped<INotificationDestinationProvider, NotificationDiscordSender>();
builder.Services.AddScoped<INotificationDestinationService, NotificationDestinationService>();
builder.Services.AddSingleton<InboxNotificationBroadcaster>();
builder.Services.AddSingleton<IInboxNotificationWriter, InboxNotificationWriter>();
builder.Services.AddScoped<IInboxNotificationService, InboxNotificationService>();
builder.Services.AddHostedService<InboxNotificationRetentionWorker>();
builder.Services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
builder.Services.AddScoped<INotificationActivityService, NotificationActivityService>();
builder.Services.AddHttpClient(SimpleFinService.ClientName)
    .RemoveAllLoggers()
    .ConfigureHttpClient(client =>
    {
        client.MaxResponseContentBufferSize = SimpleFinService.MaxResponseContentBufferSize;
        // SimpleFIN can take close to a minute per response, and redirects add to that.
        client.Timeout = TimeSpan.FromMinutes(5);
    })
    .ConfigurePrimaryHttpMessageHandler(services =>
        PublicNetworkHttpHandler.Create(
            services.GetRequiredService<IStringLocalizer<ResponseStrings>>(),
            services.GetRequiredService<OutboundTargetAllowlist>().AllowsPublicDestination
        )
    );
builder.Services.AddHttpClient(
    AppUpdateService.GitHubHttpClientName,
    client =>
    {
        client.BaseAddress = new Uri("https://api.github.com/");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        client.DefaultRequestHeaders.UserAgent.ParseAdd("BudgetBoard");
    }
);
builder.Services.AddSingleton<IAppUpdateService, AppUpdateService>();
builder.Services.AddScoped<IAppUpdateNotificationService, AppUpdateNotificationService>();
builder.Services.AddHostedService<TransactionImportWorker>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// This is needed for reverse proxy
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

// Register the new provisioning service after Identity is configured
builder.Services.AddScoped<IExternalUserProvisioningService, ExternalUserProvisioningService>();

// ApplicationUserController depends on this service even when OIDC is disabled.
// OIDC settings are validated before the service exchanges a code.
builder.Services.AddScoped<IOidcTokenService, OidcTokenService>();

if (!builder.Configuration.GetValue<bool>("DISABLE_AUTO_SYNC"))
{
    var syncIntervalHours = builder.Configuration.GetValue<int?>("SYNC_INTERVAL_HOURS") ?? 8;
    if (syncIntervalHours is < 1 or > 24)
    {
        throw new ArgumentOutOfRangeException(
            "SYNC_INTERVAL_HOURS",
            "SYNC_INTERVAL_HOURS must be between 1 and 24"
        );
    }
    var syncHours = string.Join(
        ",",
        Enumerable.Range(0, 24).Where(hour => hour % syncIntervalHours == 0)
    );
    // SimpleFIN is slower on the hour, when many clients sync, so pick another minute.
    var syncMinute = Random.Shared.Next(1, 60);

    builder.Services.AddQuartz(options =>
    {
        var jobKey = new JobKey("SyncBackgroundJob");
        options.AddJob<SyncBackgroundJob>(opts => opts.WithIdentity(jobKey));

        options.AddTrigger(trigger =>
            trigger
                .ForJob(jobKey)
                .WithIdentity("SyncBackgroundJob.Startup")
                .StartNow()
        );
        options.AddTrigger(trigger =>
            trigger
                .ForJob(jobKey)
                .WithIdentity("SyncBackgroundJob.Schedule")
                .WithCronSchedule(
                    $"0 {syncMinute} {syncHours} * * ?",
                    schedule => schedule.InTimeZone(TimeZoneInfo.Local)
                )
        );
    });

    builder.Services.AddQuartzHostedService(options =>
    {
        options.WaitForJobsToComplete = true;
    });
}

// Used to abstract datetime
builder.Services.AddSingleton<INowProvider, NowProvider>();

// Add the services
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<ITransactionService, TransactionService>();
builder.Services.AddScoped<ITransactionImportService, TransactionImportService>();
builder.Services.AddScoped<ITagService, TagService>();
builder.Services.AddScoped<IRecurringRuleService, RecurringRuleService>();
builder.Services.AddScoped<IBudgetService, BudgetService>();
builder.Services.AddScoped<IBalanceService, BalanceService>();
builder.Services.AddScoped<ITransactionCategoryService, TransactionCategoryService>();
builder.Services.AddScoped<IAccountTypeService, AccountTypeService>();
builder.Services.AddScoped<IGoalService, GoalService>();
builder.Services.AddScoped<IInstitutionService, InstitutionService>();
builder.Services.AddScoped<SyncService>();
builder.Services.AddScoped<ISyncService>(services =>
    new NotificationSyncService(
        services.GetRequiredService<SyncService>(),
        services.GetRequiredService<INotificationDispatcher>(),
        services.GetRequiredService<IStringLocalizer<ApiResponseStrings>>(),
        services.GetRequiredService<IStringLocalizer<ApiLogStrings>>(),
        services.GetRequiredService<ILogger<NotificationSyncService>>(),
        services.GetRequiredService<INotificationActivityService>(),
        services.GetRequiredService<INotificationReminderService>(),
        services.GetRequiredService<IAppUpdateNotificationService>()
    )
);
builder.Services.AddScoped<
    INotificationReminderService,
    RecurringReminderNotificationService
>();
builder.Services.AddScoped<ISimpleFinService, SimpleFinService>();
builder.Services.AddScoped<ILunchFlowService, LunchFlowService>();
builder.Services.AddScoped<IApplicationUserService, ApplicationUserService>();
builder.Services.AddScoped<ISuperuserService, SuperuserService>();
builder.Services.AddScoped<SuperuserMaintenanceCommand>();
builder.Services.AddScoped<IUserSettingsService, UserSettingsService>();
builder.Services.AddScoped<IAutomaticRuleService, AutomaticRuleService>();
builder.Services.AddScoped<IAssetService, AssetService>();
builder.Services.AddScoped<IAssetTypeService, AssetTypeService>();
builder.Services.AddScoped<IValueService, ValueService>();
builder.Services.AddScoped<IWidgetSettingsService, WidgetSettingsService>();
builder.Services.AddScoped<INetWorthWidgetLineService, NetWorthWidgetLineService>();
builder.Services.AddScoped<INetWorthWidgetCategoryService, NetWorthWidgetCategoryService>();
builder.Services.AddScoped<INetWorthWidgetGroupService, NetWorthWidgetGroupService>();
builder.Services.AddScoped<ISimpleFinOrganizationService, SimpleFinOrganizationService>();
builder.Services.AddScoped<ISimpleFinAccountService, SimpleFinAccountService>();
builder.Services.AddScoped<
    IAutomaticTransactionCategorizerService,
    AutomaticTransactionCategorizerService
>();
builder.Services.AddScoped<ILunchFlowAccountService, LunchFlowAccountService>();
builder.Services.AddScoped<IDemoSeedService, DemoSeedService>();

// Enabling demo mode will clear the database and seed demo data on startup.
// THIS SHOULD NOT BE ENABLED IN TYPICAL DEPLOYMENTS!
if (demoModeEnabled)
{
    builder.Services.AddQuartz(options =>
    {
        var jobKey = new JobKey("DemoResetJob");
        options.AddJob<DemoResetJob>(opts => opts.WithIdentity(jobKey));

        options.AddTrigger(trigger =>
            trigger
                .ForJob(jobKey)
                // Allow a minute for everything to settle after boot before starting the job
                .StartAt(DateTimeOffset.UtcNow.AddMinutes(1))
                .WithSimpleSchedule(schedule =>
                    schedule.WithInterval(TimeSpan.FromHours(4)).RepeatForever()
                )
        );
    });

    // NOTE: AddQuartzHostedService may already be registered by the sync job block above.
    // Quartz deduplicates the hosted service registration internally, so this is safe.
    builder.Services.AddQuartzHostedService(options =>
    {
        options.WaitForJobsToComplete = true;
    });
}

var app = builder.Build();
var outboundTargetAllowlist = app.Services.GetRequiredService<OutboundTargetAllowlist>();
var outboundLogLocalizer = app.Services.GetRequiredService<IStringLocalizer<LogStrings>>();
if (outboundTargetAllowlist.IsEmpty)
{
    app.Logger.LogWarning(
        "{LogMessage}",
        outboundLogLocalizer["OutboundTargetsEmptyLog"]
    );
}
else if (outboundTargetAllowlist.AllowsAll)
{
    app.Logger.LogWarning(
        "{LogMessage}",
        outboundLogLocalizer["OutboundTargetsAllowAllLog"]
    );
}
else
{
    app.Logger.LogInformation(
        "{LogMessage}",
        outboundLogLocalizer["OutboundTargetsAllowedLog", outboundTargetAllowlist.ToString()]
    );
}

if (args.Length > 0 && string.Equals(args[0], "admin", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        var operationCoordinator =
            app.Services.GetRequiredService<IDatabaseOperationCoordinator>();
        await using var operationLocks =
            await operationCoordinator.AcquireExclusiveDatabaseOperationLocksAsync(
            CancellationToken.None
        );
        using var commandScope = app.Services.CreateScope();
        var commandDbContext = commandScope.ServiceProvider.GetRequiredService<UserDataContext>();
        await commandDbContext.Database.MigrateAsync();
        var command = commandScope.ServiceProvider.GetRequiredService<SuperuserMaintenanceCommand>();
        Environment.ExitCode = await command.RunAsync(args.Skip(1).ToArray());
    }
    catch (Exception exception)
    {
        app.Services
            .GetRequiredService<ILogger<Program>>()
            .LogError(
                exception,
                "{LogMessage}",
                app.Services
                    .GetRequiredService<IStringLocalizer<ApiLogStrings>>()
                    ["OfflineAdministratorCommandFailedLog"]
            );
        Console.Error.WriteLine(
            app.Services
                .GetRequiredService<IStringLocalizer<ApiResponseStrings>>()
                ["OfflineAdminCommandFailed"]
                .Value
        );
        Environment.ExitCode = 1;
    }

    return;
}

// Log authentication configuration
var logger = app.Services.GetRequiredService<ILogger<Program>>();
var logLocalizer = app.Services.GetRequiredService<IStringLocalizer<LogStrings>>();
var disableNewUsers = builder.Configuration.GetValue<bool>("DISABLE_NEW_USERS");

if (disableLocalAuth)
{
    logger.LogInformation("Local authentication disabled - OIDC only");
}
else if (oidcEnabled)
{
    logger.LogInformation("Both local and OIDC authentication enabled");
}
else
{
    logger.LogInformation("Local authentication only");
}

if (disableNewUsers)
{
    logger.LogInformation("New user creation disabled - existing users only");
}
else
{
    logger.LogInformation("New user creation enabled");
}

if (demoModeEnabled)
{
    logger.LogInformation("Demo mode enabled - certain operations are disabled");
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders();

// Keep health probes out of request logs while logging all other requests.
app.UseWhen(
    context => !context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase),
    branch => branch.UseSerilogRequestLogging()
);

// Create routes for the identity endpoints
var smtpConfigured =
    !string.IsNullOrWhiteSpace(emailSender)
    && !string.IsNullOrWhiteSpace(builder.Configuration["EMAIL_SMTP_HOST"]);
app.MyMapIdentityApi<ApplicationUser>(
    new BudgetBoard.Overrides.IdentityApiEndpointRouteBuilderOptions()
    {
        ExcludeRegisterPost =
            builder.Configuration.GetValue<bool>("DISABLE_NEW_USERS") || disableLocalAuth,
        ExcludeLoginPost = disableLocalAuth,
        ExcludeLogoutPost = false, // Keep logout available even with OIDC
        ExcludeResendConfirmationEmailPost = disableLocalAuth || !smtpConfigured,
        ExcludeForgotPasswordPost = disableLocalAuth || !smtpConfigured,
        ExcludeResetPasswordPost = disableLocalAuth || !smtpConfigured,
        ExcludeConfirmEmailGet = disableLocalAuth || !smtpConfigured,
    }
);

// Activate the CORS policy
app.UseRouting();
app.UseCors(MyAllowSpecificOrigins);
app.UseMiddleware<DatabaseOperationLockMiddleware>();

// Authenticate after CORS so later authorization challenges retain CORS headers.
// Rate limiting follows authentication because some partitions use the authenticated user.
app.UseAuthentication();
app.UseRateLimiter();

// Add localization after authentication so the user language provider can access the identity.
var supportedCultures = SupportedLanguages.SupportedCultureNames.ToArray();
var localizationOptions = new RequestLocalizationOptions()
    .SetDefaultCulture(supportedCultures[0])
    .AddSupportedCultures(supportedCultures)
    .AddSupportedUICultures(supportedCultures);

// Insert custom user language provider at the beginning of the list
// Falls back to browser locale if user hasn't configured a language
localizationOptions.RequestCultureProviders.Insert(0, new UserLanguageCultureProvider());

app.UseRequestLocalization(localizationOptions);
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();
app.UseMiddleware<DatabaseMaintenanceMiddleware>();

app.MapHealthChecks("/health")
    .AllowAnonymous()
    .WithMetadata(new AllowDuringDatabaseMaintenanceAttribute());
app.MapControllers();

// Coordinate startup database changes with other running server instances.
{
    var operationCoordinator =
        app.Services.GetRequiredService<IDatabaseOperationCoordinator>();
    await using var operationLocks =
        await operationCoordinator.AcquireExclusiveDatabaseOperationLocksAsync(
        CancellationToken.None
    );

    if (operationCoordinator.MaintenanceMarkerExists)
    {
        logger.LogWarning("Database restore recovery is pending; startup database changes are deferred.");
    }
    else
    {
        logger.LogInformation("{LogMessage}", logLocalizer["DatabaseMigrationStartingLog"]);
        using var serviceScope = app.Services.CreateScope();
        var dbContext = serviceScope.ServiceProvider.GetRequiredService<UserDataContext>();
        var migrationRunner =
            serviceScope.ServiceProvider.GetRequiredService<DatabaseMigrationRunner>();
        var migrationSucceeded = await migrationRunner.RunAsync(dbContext);

        if (!migrationSucceeded)
        {
            Environment.ExitCode = 1;
            return;
        }

        // Enabling demo mode will clear the database and seed demo data on startup.
        // THIS SHOULD NOT BE ENABLED IN TYPICAL DEPLOYMENTS!
        if (demoModeEnabled)
        {
            logger.LogInformation("Demo mode enabled: seeding initial demo data on startup…");
            using var seedScope = app.Services.CreateScope();
            var demoSeedService = seedScope.ServiceProvider.GetRequiredService<IDemoSeedService>();
            await demoSeedService.ResetAndSeedAsync();
        }

        using (var bootstrapScope = app.Services.CreateScope())
        {
            var superuserService = bootstrapScope.ServiceProvider.GetRequiredService<ISuperuserService>();
            await superuserService.EnsureRoleAndBootstrapAsync();
        }
    }
}

app.Run();
