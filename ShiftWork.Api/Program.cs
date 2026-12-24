using DotNetEnv;
using Amazon.S3;
using Amazon;
using Amazon.Extensions.NETCore.Setup;
using FirebaseAdmin;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Threading.RateLimiting;
using ShiftWork.Api.Data;
using ShiftWork.Api.Services;
using ShiftWork.Api.Services.Accounts;
using ShiftWork.Api.Helpers;
using ShiftWork.Api.Authorization;
using AutoMapper;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using OpenTelemetry.Metrics;
using OpenTelemetry.Exporter;

// Load environment variables from .env file
Env.TraversePath().Load();
//Env.Load();

var builder = WebApplication.CreateBuilder(args);
var accountsCommand = args.Length > 0 && args[0] == "accounts";
if (accountsCommand) builder.Logging.ClearProviders(); // its answer is what the administrator reads

// Initialize Firebase Auth configuration
var firebaseProjectId = Environment.GetEnvironmentVariable("FIREBASE_PROJECT_ID");
var firebaseAuthDomain = Environment.GetEnvironmentVariable("FIREBASE_AUTH_DOMAIN");
var firebaseApiKey = Environment.GetEnvironmentVariable("FIREBASE_API_KEY");

if (string.IsNullOrEmpty(firebaseProjectId))
{
    throw new InvalidOperationException("FIREBASE_PROJECT_ID is not set in the environment.");
}
//FirebaseApp.Create();

// The configuration builder automatically adds various sources, including environment variables.
// By calling Env.Load(), the variables from your .env file are loaded into the environment
// and become accessible to your application.

// Add services to the container.

// TODO: Refactor to use IConfiguration and the options pattern for connection strings and other settings.
// This will allow for more flexible configuration sources (e.g., appsettings.json, environment variables, Azure Key Vault).
// Example: var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
// TODO: Refactor to use IConfiguration and the options pattern for connection strings and other settings.
// This will allow for more flexible configuration sources (e.g., appsettings.json, environment variables, Azure Key Vault).
// Example: var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
// Configure DbContext using the connection string from the .env file.
var connectionString = Environment.GetEnvironmentVariable("DB_CONNECTION_STRING");
if (string.IsNullOrEmpty(connectionString))
{
    // You can provide a fallback or throw an exception if the connection string is not found.
    throw new InvalidOperationException("DB_CONNECTION_STRING is not set in the environment.");
}

builder.Services.AddDbContext<ShiftWorkContext>((sp, options) =>
{
    options.UseLoqzenDatabase(connectionString);
    options.AddInterceptors(sp.GetRequiredService<AuditInterceptor>());
});

builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database", tags: new[] { "ready" });

// Metrics: ASP.NET Core's built-in http.server.request.duration (error rate, p95 latency, 401/403/429
// rate — see Docs/W6_DASHBOARDS_AND_ALERTS.md §1-3) plus the app's own counters (§4-5, see
// Helpers/AppMetrics.cs), scraped by Prometheus via the token-gated /metrics endpoint below.
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddMeter("ShiftWork.Api")
        .AddPrometheusExporter());

// Add In-Memory Caching service, used by several controllers.
builder.Services.AddMemoryCache();

// Configure AWS Region from environment (.env), required for S3 client
var awsRegion = Environment.GetEnvironmentVariable("AWS_REGION")
                ?? Environment.GetEnvironmentVariable("AWS_DEFAULT_REGION");
if (string.IsNullOrWhiteSpace(awsRegion))
{
    throw new InvalidOperationException("AWS_REGION (or AWS_DEFAULT_REGION) is not set in the environment.");
}
builder.Services.AddDefaultAWSOptions(new AWSOptions
{
    Region = RegionEndpoint.GetBySystemName(awsRegion)
});

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDistributedMemoryCache(options =>
    {
        options.SizeLimit = 200 * 1024 * 1024; // 200MB
    });
}
else
{
    builder.Services.AddDistributedMemoryCache(options =>
    {
        options.SizeLimit = 2000 * 1024 * 1024; // 2000MB
    });

//    builder.Services.AddStackExchangeRedisCache(options =>
//    {
//        options.Configuration = $"{builder.Configuration["Redis:url"]}:{builder.Configuration["Redis:port"]}";
//        options.InstanceName = "shift";
//    });
}

// Register your application's services
builder.Services.AddScoped<IAreaService, AreaService>();
builder.Services.AddScoped<ICostCodeService, CostCodeService>();
builder.Services.AddScoped<IProcoreService, ProcoreService>();
builder.Services.AddSingleton(new ShiftWork.Api.Helpers.ProcoreHosts(
    Environment.GetEnvironmentVariable(ShiftWork.Api.Helpers.ProcoreHosts.Variable)));
builder.Services.AddSingleton(new ShiftWork.Api.Helpers.ProcoreSecrets(
    Environment.GetEnvironmentVariable(ShiftWork.Api.Helpers.ProcoreSecrets.KeyVariable),
    Environment.GetEnvironmentVariable(ShiftWork.Api.Helpers.ProcoreSecrets.PreviousKeyVariable)));
builder.Services.AddScoped<ICompanyService, CompanyService>();
builder.Services.AddScoped<ILocationService, LocationService>();
builder.Services.AddScoped<IPeopleService, PeopleService>();
builder.Services.AddScoped<IPlanEnforcementService, PlanEnforcementService>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddScoped<IRolePermissionService, RolePermissionService>();
builder.Services.AddScoped<IUserRoleService, UserRoleService>();
builder.Services.AddScoped<IRoleGrantRule, RoleGrantRule>();
builder.Services.AddScoped<ICompanyUserProfileService, CompanyUserProfileService>();
builder.Services.AddScoped<IPermissionSeedService, PermissionSeedService>();
builder.Services.AddScoped<IRoleSeedService, RoleSeedService>();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<ICompanyUserProfileService, CompanyUserProfileService>();
builder.Services.AddScoped<IScheduleService, ScheduleService>();
builder.Services.AddScoped<IScheduleShiftService, ScheduleShiftService>();
builder.Services.AddScoped<IShiftCheckService, ShiftCheckService>();
builder.Services.AddScoped<ISeatRuleService, SeatRuleService>();
builder.Services.AddScoped<ICompanyBoundsService, CompanyBoundsService>();
builder.Services.AddScoped<IShiftLockService, ShiftLockService>();
builder.Services.AddScoped<ITaskShiftService, TaskShiftService>();
builder.Services.AddScoped<IAwsS3Service, AwsS3Service>();
builder.Services.AddScoped<AuditInterceptor>();
builder.Services.AddSingleton<IHttpContextAccessor, HttpContextAccessor>();
builder.Services.AddScoped<ICompanyUserService, CompanyUserService>();
builder.Services.AddScoped<IShiftEventService, ShiftEventService>();
builder.Services.AddScoped<INfcPunchService, NfcPunchService>();
builder.Services.AddScoped<IPhonePunchService, PhonePunchService>();
builder.Services.AddScoped<IScheduleShiftSummaryService, ScheduleShiftSummaryService>();
builder.Services.AddScoped<IKioskService, KioskService>();
builder.Services.AddScoped<IKioskDeviceService, KioskDeviceService>();
builder.Services.AddScoped<IKioskAdminPasswordService, KioskAdminPasswordService>();
builder.Services.AddScoped<IPtoService, PtoService>();
builder.Services.AddScoped<ITimeOffDecisionService, TimeOffDecisionService>();
builder.Services.AddScoped<IReplacementService, ReplacementService>();
builder.Services.AddScoped<IShiftOfferService, ShiftOfferService>();
builder.Services.AddScoped<ICompanySettingsService, CompanySettingsService>();
builder.Services.AddScoped<IScheduleValidationService, ScheduleValidationService>();
builder.Services.AddScoped<ICompanyTimeZoneService, CompanyTimeZoneService>();
builder.Services.AddScoped<IWorkedTimeService, WorkedTimeService>();
builder.Services.AddScoped<IActingPersonService, ActingPersonService>();
builder.Services.AddScoped<ISiteAccessService, SiteAccessService>();
builder.Services.AddScoped<IPunchCallerService, PunchCallerService>();
builder.Services.AddScoped<IPlannedShiftService, PlannedShiftService>();
builder.Services.AddScoped<IOvertimeOutlookService, OvertimeOutlookService>();
builder.Services.AddSingleton<ShiftNotices>();
builder.Services.AddHostedService<ShiftNoticesHostedService>();
builder.Services.AddScoped<IAttendanceService, AttendanceService>();
builder.Services.AddHostedService<ClockReminderHostedService>();
builder.Services.AddScoped<ITimesheetDayService, TimesheetDayService>();
builder.Services.AddScoped<IOwnHoursService, OwnHoursService>();
builder.Services.AddScoped<IPayrollExportService, PayrollExportService>();
builder.Services.AddScoped<IBreakRuleService, BreakRuleService>();
builder.Services.AddScoped<ShiftWork.Api.Services.IBreakRuleService, ShiftWork.Api.Services.BreakRuleService>();
builder.Services.AddScoped<IMyHoursService, MyHoursService>();
builder.Services.AddScoped<IMyProfileService, MyProfileService>();
builder.Services.AddScoped<IShiftSummaryApprovalService, ShiftSummaryApprovalService>();
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();
builder.Services.AddScoped<IAuditHistoryService, AuditHistoryService>();
builder.Services.AddSingleton<NotificationLocalizer>();
builder.Services.AddScoped<PushNotificationService>();
builder.Services.AddScoped<IWebhookService, WebhookService>();
builder.Services.AddHttpClient();
builder.Services.AddHttpClient("weather");
ShiftWork.Api.Helpers.ProcoreHttp.AddProcoreClient(builder.Services);

// v2 Content & Communication services
builder.Services.AddScoped<IBulletinService, BulletinService>();
builder.Services.AddScoped<IWeatherService, WeatherService>();
builder.Services.AddScoped<IDailyReportService, DailyReportService>();
builder.Services.AddScoped<IReportPhotoStore, ReportPhotoStore>();
builder.Services.AddScoped<IDocumentService, DocumentService>();
builder.Services.AddScoped<ICredentialService, CredentialService>();
builder.Services.AddScoped<ISafetyService, SafetyService>();
builder.Services.AddHostedService<SafetyNotificationHostedService>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

// Registration & Onboarding feature services
builder.Services.AddScoped<ISandboxService, SandboxService>();
builder.Services.AddScoped<IPlanService, PlanService>();
builder.Services.AddSingleton(StripeSettings.FromEnvironment());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IStripeGateway, StripeGateway>();
builder.Services.AddScoped<IBillingService, BillingService>();
builder.Services.AddScoped<IStripeWebhookService, StripeWebhookService>();

// Loqzen's own accounts
builder.Services.AddLoqzenAccounts();
builder.Services.AddSingleton<AccountEmailQueue>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<AccountEmailQueue>());
builder.Services.AddHostedService<AccountCleanup>();
builder.Services.AddScoped<IAccountDeletionService, AccountDeletionService>();
builder.Services.AddScoped<IDepartureNotices, DepartureNotices>();
builder.Services.AddScoped<IFileDeletions, FileDeletions>();
builder.Services.AddSingleton<MaintenanceSignal>();
builder.Services.AddScoped<IAfterDeletion, AfterDeletion>();
builder.Services.AddSingleton<ErrorRowsPerAddress>();
builder.Services.AddScoped<IErrorReportService, ErrorReportService>();
builder.Services.AddSingleton(sp => new ErrorReportAlerts(sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<AccountEmailQueue>().Add,
    sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<ErrorReportAlerts>>()));
builder.Services.AddHostedService<MaintenanceWorker>();

// Rate limiting: protect /api/auth/register from brute-force / account enumeration
builder.Services.AddSingleton<LoginAttempts>();
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("registration-limit", opt =>
    {
        opt.Window = TimeSpan.FromHours(1);
        opt.PermitLimit = 5;
        opt.QueueLimit = 0;
        opt.AutoReplenishment = true;
    });
    // Brute-force protection for 4-digit kiosk PINs (see Helpers/RateLimitPolicies.cs)
    options.AddPinVerifyPolicies();
    options.AddAccountPolicies();
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});


// Your AuthController uses AutoMapper, so you need to add it and its DI package.
// Run: dotnet add package AutoMapper.Extensions.Microsoft.DependencyInjection
builder.Services.AddAutoMapper(AppDomain.CurrentDomain.GetAssemblies());

// Configure authentication: supports both Firebase JWTs and custom API JWTs.
// "Combined" policy scheme automatically forwards to the correct validator based on token issuer.
var jwtSecret = ApiToken.ResolveSecret(builder.Configuration, builder.Environment.IsDevelopment());
var signingKeys = new SigningKeys(jwtSecret, ApiToken.ResolvePrevious(Environment.GetEnvironmentVariable(ApiToken.PreviousSecretVariable)));
builder.Services.AddSingleton(signingKeys);

// Its own secret where one is set; otherwise one derived from the sessions' key, which every server already has.
var kioskSecret = Environment.GetEnvironmentVariable(ShiftWork.Api.Helpers.KioskSecretBox.SecretVariable);
builder.Services.AddSingleton(new ShiftWork.Api.Helpers.KioskSecretBox(kioskSecret, signingKeys.Current, signingKeys.Previous));
builder.Services.AddSingleton<ShiftWork.Api.Helpers.KioskClockLimiter>();

// A session with an id can be ended before its token expires.
var refuseEndedSessions = new JwtBearerEvents
{
    OnTokenValidated = async context =>
    {
        if (UserClaims.SessionId(context.Principal!) is { } sessionId &&
            !await context.HttpContext.RequestServices.GetRequiredService<IAccountSessionService>().IsOpenAsync(sessionId))
            context.Fail("The session has ended.");
    }
};
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = "Combined";
    options.DefaultChallengeScheme = "Combined";
    options.DefaultScheme = "Combined";
})
.AddPolicyScheme("Combined", "Firebase or API JWT", policyOptions =>
{
    policyOptions.ForwardDefaultSelector = context =>
    {
        var authorization = context.Request.Headers["Authorization"].FirstOrDefault();
        if (!string.IsNullOrEmpty(authorization) && authorization.StartsWith("Bearer "))
        {
            var token = authorization["Bearer ".Length..].Trim();
            try
            {
                var jwtHandler = new JwtSecurityTokenHandler();
                if (jwtHandler.CanReadToken(token))
                {
                    var jwtToken = jwtHandler.ReadJwtToken(token);
                    if (jwtToken.Issuer == ApiToken.Issuer)
                        return "ApiJwt";
                    if (jwtToken.Issuer == AccountAccessToken.Issuer)
                        return "Account";
                }
            }
            catch { /* fall through to Firebase */ }
        }
        return JwtBearerDefaults.AuthenticationScheme;
    };
})
.AddJwtBearer(options =>
{
    // Firebase JWTs are validated against Google's public keys via Authority
    options.Authority = $"https://securetoken.google.com/{firebaseProjectId}";
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = $"https://securetoken.google.com/{firebaseProjectId}",
        ValidateAudience = true,
        ValidAudience = firebaseProjectId,
        ValidateLifetime = true
        // Do not set IssuerSigningKey for Firebase; keys are resolved via Authority metadata
    };
})
.AddJwtBearer("ApiJwt", apiJwtOptions =>
{
    // Custom JWT for direct API authentication (mobile app when Firebase is disabled)
    apiJwtOptions.TokenValidationParameters = ApiToken.Validation(signingKeys.Current, signingKeys.Previous);
    apiJwtOptions.Events = refuseEndedSessions;
})
.AddJwtBearer("Account", accountOptions =>
{
    // "sub" must stay "sub": NameIdentifier is the company's user, added by AccountClaimsTransformation.
    accountOptions.MapInboundClaims = false;
    accountOptions.TokenValidationParameters = AccountAccessToken.Validation(signingKeys);
    accountOptions.Events = refuseEndedSessions;
});

var apiCorsPolicy = "ApiCorsPolicy";

builder.Services.AddCors(options =>
{
    options.AddPolicy(name: apiCorsPolicy,
                      builder =>
                      {
                          // In development, allow all origins for mobile app testing
                          if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") == "Development")
                          {
                              builder.AllowAnyOrigin()
                                    .AllowAnyHeader()
                                    .AllowAnyMethod()
                                    // The web page is on another address and may read only the headers named here.
                                    .WithExposedHeaders("X-Problem-Codes");
                          }
                          else
                          {
                              builder.WithOrigins("http://localhost:4200",
                                  "http://localhost:8080",
                                  "http://localhost:8081",                                  
                                  // Docker Desktop for Windows
                                  "http://host.docker.internal:4200",
                                  "https://mcp.loqzen.com",
                                  "https://app.loqzen.com",
                                  "https://endpoint.shift-clock.com",                                  
                                  "https://mcp.shift-clock.com",                                  
                                  "https://app.shift-clock.com")// Expo dev server for iOS
                                  // AWS Elastic Beanstalk)
                                .AllowAnyHeader()
                                .AllowAnyMethod()
                                .WithExposedHeaders("X-Problem-Codes")
                                .AllowCredentials();
                          }
                          //.WithMethods("OPTIONS", "GET");
                      });
});

builder.Services.AddControllers(options =>
    {
        options.Filters.Add<RouteCompanyFilter>();
        options.Filters.Add<ProblemCodeFilter>();
        // A type filter does not take its order from the class.
        options.Filters.Add<SiteScopeFilter>(SiteScopeFilter.RunsAt);
    })
    .AddJsonOptions(options =>
    {
        // camelCase for all API responses so Angular/Mobile clients can use their
        // native camelCase models without manual mapping.
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        // Ensure all DateTime values round-trip as UTC with Z suffix.
        // This prevents timezone drift when clients parse and re-serialize dates.
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new UtcNullableDateTimeJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new CleanTextJsonConverter());
    });

// Add AWS S3 client. Requires the AWSSDK.Extensions.NETCore.Setup package.
S3PresignHelper.UseCurrentSignature();
builder.Services.AddAWSService<IAmazonS3>();
builder.Services.AddSingleton<PhotoLinks>();
builder.Services.AddOptions<Microsoft.AspNetCore.Mvc.JsonOptions>().Configure<PhotoLinks>((json, links) =>
    json.JsonSerializerOptions.TypeInfoResolver =
        new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { links.SignPhotoUrls } });
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("people.read", policy => policy.Requirements.Add(new PermissionRequirement("people.read")));
    options.AddPolicy("people.create", policy => policy.Requirements.Add(new PermissionRequirement("people.create")));
    options.AddPolicy("people.update", policy => policy.Requirements.Add(new PermissionRequirement("people.update")));
    options.AddPolicy("people.delete", policy => policy.Requirements.Add(new PermissionRequirement("people.delete")));

    options.AddPolicy("locations.read", policy => policy.Requirements.Add(new PermissionRequirement("locations.read")));
    options.AddPolicy("locations.create", policy => policy.Requirements.Add(new PermissionRequirement("locations.create")));
    options.AddPolicy("locations.update", policy => policy.Requirements.Add(new PermissionRequirement("locations.update")));
    options.AddPolicy("locations.delete", policy => policy.Requirements.Add(new PermissionRequirement("locations.delete")));

    options.AddPolicy("areas.read", policy => policy.Requirements.Add(new PermissionRequirement("areas.read")));
    options.AddPolicy("areas.create", policy => policy.Requirements.Add(new PermissionRequirement("areas.create")));
    options.AddPolicy("areas.update", policy => policy.Requirements.Add(new PermissionRequirement("areas.update")));
    options.AddPolicy("areas.delete", policy => policy.Requirements.Add(new PermissionRequirement("areas.delete")));

    options.AddPolicy("tasks.read", policy => policy.Requirements.Add(new PermissionRequirement("tasks.read")));
    options.AddPolicy("tasks.create", policy => policy.Requirements.Add(new PermissionRequirement("tasks.create")));
    options.AddPolicy("tasks.update", policy => policy.Requirements.Add(new PermissionRequirement("tasks.update")));
    options.AddPolicy("tasks.delete", policy => policy.Requirements.Add(new PermissionRequirement("tasks.delete")));

    options.AddPolicy("roles.read", policy => policy.Requirements.Add(new PermissionRequirement("roles.read")));
    options.AddPolicy("roles.create", policy => policy.Requirements.Add(new PermissionRequirement("roles.create")));
    options.AddPolicy("roles.update", policy => policy.Requirements.Add(new PermissionRequirement("roles.update")));
    options.AddPolicy("roles.delete", policy => policy.Requirements.Add(new PermissionRequirement("roles.delete")));
    options.AddPolicy("permissions.read", policy => policy.Requirements.Add(new PermissionRequirement("permissions.read")));
    options.AddPolicy("roles.permissions.update", policy => policy.Requirements.Add(new PermissionRequirement("roles.permissions.update")));

    options.AddPolicy("company-users.read", policy => policy.Requirements.Add(new PermissionRequirement("company-users.read")));
    options.AddPolicy("company-users.update", policy => policy.Requirements.Add(new PermissionRequirement("company-users.update")));
    options.AddPolicy("company-users.roles.update", policy => policy.Requirements.Add(new PermissionRequirement("company-users.roles.update")));
    options.AddPolicy("company-users.profile.update", policy => policy.Requirements.Add(new PermissionRequirement("company-users.profile.update")));

    options.AddPolicy("audit-history.read", policy => policy.Requirements.Add(new PermissionRequirement("audit-history.read")));

    options.AddPolicy("schedules.read", policy => policy.Requirements.Add(new PermissionRequirement("schedules.read")));
    options.AddPolicy("schedules.create", policy => policy.Requirements.Add(new PermissionRequirement("schedules.create")));
    options.AddPolicy("schedules.update", policy => policy.Requirements.Add(new PermissionRequirement("schedules.update")));
    options.AddPolicy("schedules.delete", policy => policy.Requirements.Add(new PermissionRequirement("schedules.delete")));
    // Checking a shift before saving it is part of creating it as much as of changing it.
    options.AddPolicy("schedules.check", policy => policy.Requirements.Add(new PermissionRequirement("schedules.create", "schedules.update")));

    options.AddPolicy("schedule-shifts.read", policy => policy.Requirements.Add(new PermissionRequirement("schedule-shifts.read")));
    options.AddPolicy("schedule-shifts.create", policy => policy.Requirements.Add(new PermissionRequirement("schedule-shifts.create")));
    options.AddPolicy("schedule-shifts.update", policy => policy.Requirements.Add(new PermissionRequirement("schedule-shifts.update")));
    options.AddPolicy("schedule-shifts.delete", policy => policy.Requirements.Add(new PermissionRequirement("schedule-shifts.delete")));

    options.AddPolicy("schedule-shift-summaries.read", policy => policy.Requirements.Add(new PermissionRequirement("schedule-shift-summaries.read")));
    options.AddPolicy("shift-summary-approvals.update", policy => policy.Requirements.Add(new PermissionRequirement("shift-summary-approvals.update")));

    options.AddPolicy("shift-events.read", policy => policy.Requirements.Add(new PermissionRequirement("shift-events.read")));
    options.AddPolicy("shift-events.create", policy => policy.Requirements.Add(new PermissionRequirement("shift-events.create")));
    options.AddPolicy("shift-events.update", policy => policy.Requirements.Add(new PermissionRequirement("shift-events.update")));
    options.AddPolicy("shift-events.delete", policy => policy.Requirements.Add(new PermissionRequirement("shift-events.delete")));
    options.AddPolicy("shift-events.geofence-flags.review", policy => policy.Requirements.Add(new PermissionRequirement("shift-events.geofence-flags.review")));

    options.AddPolicy("active-sites.view", policy => policy.Requirements.Add(new PermissionRequirement("active-sites.view")));

    options.AddPolicy("timeoff-requests.read", policy => policy.Requirements.Add(new PermissionRequirement("timeoff-requests.read")));
    options.AddPolicy("timeoff-requests.create", policy => policy.Requirements.Add(new PermissionRequirement("timeoff-requests.create")));
    options.AddPolicy("timeoff-requests.approve", policy => policy.Requirements.Add(new PermissionRequirement("timeoff-requests.approve")));
    options.AddPolicy("timeoff-requests.delete", policy => policy.Requirements.Add(new PermissionRequirement("timeoff-requests.delete")));
    // Whose request it is decides which of these is enough.
    options.AddPolicy("timeoff-requests.cancel", policy => policy.Requirements.Add(new PermissionRequirement("timeoff-requests.create", "timeoff-requests.delete", "timeoff-requests.approve")));

    options.AddPolicy("pto.read", policy => policy.Requirements.Add(new PermissionRequirement("pto.read")));
    options.AddPolicy("pto.update", policy => policy.Requirements.Add(new PermissionRequirement("pto.update")));

    options.AddPolicy("crews.read", policy => policy.Requirements.Add(new PermissionRequirement("crews.read")));
    options.AddPolicy("crews.create", policy => policy.Requirements.Add(new PermissionRequirement("crews.create")));
    options.AddPolicy("crews.update", policy => policy.Requirements.Add(new PermissionRequirement("crews.update")));
    options.AddPolicy("crews.delete", policy => policy.Requirements.Add(new PermissionRequirement("crews.delete")));
    options.AddPolicy("crews.assign", policy => policy.Requirements.Add(new PermissionRequirement("crews.assign")));
    options.AddPolicy("person-crews.read", policy => policy.Requirements.Add(new PermissionRequirement("person-crews.read")));
    options.AddPolicy("person-crews.update", policy => policy.Requirements.Add(new PermissionRequirement("person-crews.update")));

    options.AddPolicy("company-settings.read", policy => policy.Requirements.Add(new PermissionRequirement("company-settings.read")));
    options.AddPolicy("company-settings.update", policy => policy.Requirements.Add(new PermissionRequirement("company-settings.update")));

    options.AddPolicy("device-tokens.read", policy => policy.Requirements.Add(new PermissionRequirement("device-tokens.read")));
    options.AddPolicy("device-tokens.create", policy => policy.Requirements.Add(new PermissionRequirement("device-tokens.create")));
    options.AddPolicy("device-tokens.delete", policy => policy.Requirements.Add(new PermissionRequirement("device-tokens.delete")));

    options.AddPolicy("replacement-requests.read", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.read")));
    options.AddPolicy("replacement-requests.create", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.create")));
    options.AddPolicy("replacement-requests.update", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.update")));
    // Handing a shift over is changing the schedule, so whoever may edit it may do it.
    options.AddPolicy("replacement-requests.open", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.create", "schedules.update")));
    options.AddPolicy("replacement-requests.give", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.update", "schedules.update")));
    options.AddPolicy("replacement-requests.answers", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.read", "schedules.update")));
    options.AddPolicy("replacement-requests.delete", policy => policy.Requirements.Add(new PermissionRequirement("replacement-requests.delete")));

    options.AddPolicy("companies.read", policy => policy.Requirements.Add(new PermissionRequirement("companies.read")));
    options.AddPolicy("companies.create", policy => policy.Requirements.Add(new PermissionRequirement("companies.create")));
    options.AddPolicy("companies.update", policy => policy.Requirements.Add(new PermissionRequirement("companies.update")));
    options.AddPolicy("companies.delete", policy => policy.Requirements.Add(new PermissionRequirement("companies.delete")));
    options.AddPolicy("companies.billing", policy => policy.Requirements.Add(new PermissionRequirement("companies.billing")));

    options.AddPolicy("kiosk.admin", policy => policy.Requirements.Add(new PermissionRequirement("kiosk.admin")));


    // V2 Content & Communication
    options.AddPolicy("bulletins.read", policy => policy.Requirements.Add(new PermissionRequirement("bulletins.read")));
    options.AddPolicy("bulletins.create", policy => policy.Requirements.Add(new PermissionRequirement("bulletins.create")));
    options.AddPolicy("bulletins.delete", policy => policy.Requirements.Add(new PermissionRequirement("bulletins.delete")));
    options.AddPolicy("bulletins.track-reads", policy => policy.Requirements.Add(new PermissionRequirement("bulletins.track-reads")));

    options.AddPolicy("documents.read", policy => policy.Requirements.Add(new PermissionRequirement("documents.read")));
    options.AddPolicy("documents.upload", policy => policy.Requirements.Add(new PermissionRequirement("documents.upload")));
    options.AddPolicy("documents.delete", policy => policy.Requirements.Add(new PermissionRequirement("documents.delete")));
    options.AddPolicy("documents.manage", policy => policy.Requirements.Add(new PermissionRequirement("documents.manage")));

    options.AddPolicy("credentials.read", policy => policy.Requirements.Add(new PermissionRequirement("credentials.read")));
    options.AddPolicy("credentials.create", policy => policy.Requirements.Add(new PermissionRequirement("credentials.create")));
    options.AddPolicy("credentials.update", policy => policy.Requirements.Add(new PermissionRequirement("credentials.update")));
    options.AddPolicy("credentials.delete", policy => policy.Requirements.Add(new PermissionRequirement("credentials.delete")));
    options.AddPolicy("credentials.track", policy => policy.Requirements.Add(new PermissionRequirement("credentials.track")));

    options.AddPolicy("reports.read", policy => policy.Requirements.Add(new PermissionRequirement("reports.read")));
    options.AddPolicy("reports.submit", policy => policy.Requirements.Add(new PermissionRequirement("reports.submit")));
    options.AddPolicy("reports.approve", policy => policy.Requirements.Add(new PermissionRequirement("reports.approve")));

    options.AddPolicy("safety.read", policy => policy.Requirements.Add(new PermissionRequirement("safety.read")));
    options.AddPolicy("safety.create", policy => policy.Requirements.Add(new PermissionRequirement("safety.create")));
    options.AddPolicy("safety.delete", policy => policy.Requirements.Add(new PermissionRequirement("safety.delete")));
    options.AddPolicy("safety.track", policy => policy.Requirements.Add(new PermissionRequirement("safety.track")));

    options.AddMissingPermissionPolicies(typeof(Program).Assembly);

    // Endpoints are private unless they opt out with [AllowAnonymous]: a controller added without
    // [Authorize] once let anyone assign roles, including Admin.
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
});

var app = builder.Build();

// "dotnet ShiftWork.Api.dll accounts preview|create" runs and exits, without starting the API.
if (accountsCommand)
{
    Environment.ExitCode = await AccountBackfill.RunCommandAsync(app.Services, args.ElementAtOrDefault(1), Console.Out);
    return;
}

// ── Ensure VoidedBy / VoidedAt columns exist (safe idempotent migration) ──
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ShiftWork.Api.Data.ShiftWorkContext>();
    try
    {
        db.Database.Migrate();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"⚠ Database migration failed: {ex.Message}");
        throw;
    }

    var procoreSecrets = scope.ServiceProvider.GetRequiredService<ShiftWork.Api.Helpers.ProcoreSecrets>();
    if (!procoreSecrets.HasKey)
        Console.WriteLine("⚠ SECRETS_KEY is not set (at least 32 characters): Procore credentials can't be saved, and stored ones are not encrypted.");
    ShiftWork.Api.Services.ProcoreSecretsUpgrade.AtStartAsync(db, procoreSecrets, Console.WriteLine).GetAwaiter().GetResult();

    try
    {
        var seedService = scope.ServiceProvider.GetRequiredService<IPermissionSeedService>();
        seedService.SeedAsync().GetAwaiter().GetResult();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"⚠ Permission seed failed: {ex.Message}");
    }

    try
    {
        var roleSeedService = scope.ServiceProvider.GetRequiredService<IRoleSeedService>();
        roleSeedService.SeedAsync().GetAwaiter().GetResult();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"⚠ Role seed failed: {ex.Message}");
    }
}

// Configure Firebase Authentication


// Configure the HTTP request pipeline.
if (ClientAddress.Options(Environment.GetEnvironmentVariable(ClientAddress.Variable)) is { } forwarded)
{
    app.UseForwardedHeaders(forwarded);
}
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    // Only use HTTPS redirection in production
    app.UseHttpsRedirection();
}

app.UseRateLimiter();
app.UseCors("ApiCorsPolicy");
app.UseClientVersionLog();
app.UseAuthentication();
app.UseMiddleware<SecondStepRequired>();
app.UseAuthorization();

// The Prometheus scrape endpoint is unauthenticated by design (Prometheus's scrape_configs can't do
// the app's JWT dance), but the api container's port is host-mapped in docker-compose.yml, so it's
// reachable from outside the docker network on the real deploy host. Gate it with a shared bearer
// token instead — Prometheus's scrape_configs support `authorization.credentials` natively.
var metricsScrapeToken = Environment.GetEnvironmentVariable("METRICS_SCRAPE_TOKEN");
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/metrics"))
    {
        var expected = $"Bearer {metricsScrapeToken}";
        var provided = context.Request.Headers.Authorization.ToString();
        if (string.IsNullOrEmpty(metricsScrapeToken) || provided != expected)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }
    }
    await next();
});
app.MapPrometheusScrapingEndpoint("/metrics").AllowAnonymous();

app.MapControllers();

// Liveness: process is up, no dependency checks.
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();

// Readiness: dependency checks (DB connectivity) tagged "ready".
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
}).AllowAnonymous();

app.Run();
public partial class Program { }
