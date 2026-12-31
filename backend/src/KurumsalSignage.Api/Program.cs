using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Api.Configuration;
using KurumsalSignage.Api.Endpoints;
using KurumsalSignage.Api.ErrorHandling;
using KurumsalSignage.Api.Realtime;
using KurumsalSignage.Api.Startup;
using KurumsalSignage.Application.Audit;
using KurumsalSignage.Application.Audit.Abstractions;
using KurumsalSignage.Application.Health;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Application.Quiz;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Reporting;
using KurumsalSignage.Application.Reporting.Abstractions;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Application.Training;
using KurumsalSignage.Application.Training.Abstractions;
using KurumsalSignage.Domain.Signage;
using KurumsalSignage.Infrastructure.Excel;
using KurumsalSignage.Infrastructure.Health;
using KurumsalSignage.Infrastructure.Identity;
using KurumsalSignage.Infrastructure.Media;
using KurumsalSignage.Infrastructure.Persistence;
using KurumsalSignage.Infrastructure.Storage;
using KurumsalSignage.Infrastructure.Weather;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = TurkishProblemDetails.Customize);
builder.Services.AddExceptionHandler<RequestBodyLimitExceptionHandler>();
builder.Services.AddSignalR().AddJsonProtocol(options =>
{
    options.PayloadSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddSingleton<HubConnectionRegistry>();
builder.Services.AddSingleton<IHubConnectionRegistry>(sp => sp.GetRequiredService<HubConnectionRegistry>());
builder.Services.AddSingleton<ISessionConnectionRevoker>(sp => sp.GetRequiredService<HubConnectionRegistry>());
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton(provider =>
    BootstrapAdminOptions.FromConfiguration(provider.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton(sp =>
    WeatherOptions.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton(sp =>
    WeatherGeocodingOptions.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<WeatherCache>();
builder.Services.AddSingleton<IWeatherReader>(sp => sp.GetRequiredService<WeatherCache>());
builder.Services.AddHttpClient(OpenMeteoWeatherProvider.ClientName, client =>
    client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHttpClient(OpenMeteoGeocodingProvider.ClientName, client =>
    client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<IWeatherProvider, OpenMeteoWeatherProvider>();
builder.Services.AddSingleton<IGeocodingProvider, OpenMeteoGeocodingProvider>();
builder.Services.AddSingleton<IWeatherLocationResolver, WeatherLocationResolver>();
builder.Services.AddSingleton<WeatherRefresher>();
builder.Services.AddSingleton<IWeatherRefreshTrigger>(sp => sp.GetRequiredService<WeatherRefresher>());
builder.Services.AddSingleton<WeatherRefreshLoop>();
builder.Services.AddHostedService<WeatherRefreshService>();

builder.Services.AddDbContext<SignageDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("Default") ?? string.Empty));

builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IUserSessionRepository, UserSessionRepository>();
builder.Services.AddSingleton<IPasswordHasher, IdentityPasswordHasher>();
builder.Services.AddScoped<AuthenticationService>();
builder.Services.AddScoped<UserManagementService>();
builder.Services.AddScoped<IdentitySeeder>();
builder.Services.AddScoped<ISafetyCounterRepository, SafetyCounterRepository>();
builder.Services.AddScoped<SignageBroadcastService>();
builder.Services.AddScoped<SafetyCounterService>();
builder.Services.AddSingleton(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var section = configuration.GetSection("Signage:Content");
    return SignageContentLimits.FromConfigured(
        ReadConfiguredBytes(section, "ImageMaxMb"),
        ReadConfiguredBytes(section, "VideoMaxMb"),
        ReadConfiguredBytes(section, "PdfMaxMb"));
});
builder.Services.AddOptions<FormOptions>().Configure<SignageContentLimits>((options, limits) =>
    options.MultipartBodyLengthLimit = limits.MultipartBodyLengthLimit);
builder.Services.AddSingleton(provider =>
    ContentStorageOptions.FromConfiguration(provider.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<IContentFileStorage, LocalContentFileStorage>();
builder.Services.AddScoped<ISignageContentRepository, SignageContentRepository>();
builder.Services.AddScoped<SignageContentService>();
builder.Services.AddScoped<ISignageAlertRepository, SignageAlertRepository>();
builder.Services.AddScoped<SignageAlertService>();
builder.Services.AddSingleton<ISignageAlertNotifier, SignalRSignageAlertNotifier>();
builder.Services.AddSingleton<ISignageScreenNotifier, SignalRSignageScreenNotifier>();
builder.Services.AddScoped<ITrainingSessionRepository, TrainingSessionRepository>();
builder.Services.AddSingleton(sp => LiveKitMediaOptions.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<LiveKitTokenSigner>();
builder.Services.AddHttpClient("livekit-admin", client => client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddSingleton(sp => new LiveKitAdminClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("livekit-admin"),
    sp.GetRequiredService<LiveKitMediaOptions>(),
    sp.GetRequiredService<LiveKitTokenSigner>(),
    sp.GetRequiredService<TimeProvider>(),
    sp.GetRequiredService<ILogger<LiveKitAdminClient>>()));
builder.Services.AddSingleton<ITrainingMediaServer, LiveKitMediaServer>();
builder.Services.AddScoped<IConsentStatusReader, ConsentStatusReader>();
builder.Services.AddSingleton<TrainingMediaCleanupTrigger>();
builder.Services.AddSingleton<ITrainingMediaCleanupTrigger>(sp => sp.GetRequiredService<TrainingMediaCleanupTrigger>());
builder.Services.AddScoped<TrainingMediaCleanupProcessor>();
builder.Services.AddScoped<TrainingMediaService>();
builder.Services.AddScoped<ITrainingMediaLifecycle>(sp => sp.GetRequiredService<TrainingMediaService>());
builder.Services.AddScoped<IConsentChangeObserver>(sp => sp.GetRequiredService<TrainingMediaService>());
builder.Services.AddHostedService<TrainingMediaCleanupWorker>();
builder.Services.AddScoped<TrainingService>();
builder.Services.AddSingleton<ITrainingNotifier, SignalRTrainingNotifier>();
builder.Services.AddScoped<IQuizQuestionRepository, QuizQuestionRepository>();
builder.Services.AddSingleton<IQuizWorkbook, OpenXmlQuizWorkbook>();
builder.Services.AddScoped<QuizQuestionService>();
builder.Services.AddScoped<IQuizLiveSessionRepository, QuizLiveSessionRepository>();
builder.Services.AddSingleton<IQuizLiveNotifier, SignalRQuizLiveNotifier>();
builder.Services.AddScoped<QuizLiveService>();
builder.Services.AddScoped<IQuizReportRepository, QuizReportRepository>();
builder.Services.AddScoped<IAuditLogRepository, AuditLogRepository>();
builder.Services.AddScoped<AuditLogService>();
builder.Services.AddScoped<IConsentLogRepository, ConsentLogRepository>();
builder.Services.AddScoped<ConsentService>();
builder.Services.AddSingleton<IQuizReportWorkbook, OpenXmlQuizReportWorkbook>();
builder.Services.AddScoped<QuizReportService>();
builder.Services.AddScoped<ITrainingReportRepository, TrainingReportRepository>();
builder.Services.AddSingleton<ITrainingReportWorkbook, OpenXmlTrainingReportWorkbook>();
builder.Services.AddScoped<TrainingReportService>();
builder.Services.AddScoped<ContentBodyLimitEndpointFilter>();
builder.Services.AddHostedService<DatabaseInitializer>();

builder.Services
    .AddAuthentication(AuthorizationPolicies.SessionScheme)
    .AddCookie(AuthorizationPolicies.SessionScheme, options =>
    {
        options.Cookie.Name = "ks.session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.SlidingExpiration = false;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.EventsType = typeof(SessionCookieEvents);
    });
builder.Services.AddScoped<SessionCookieEvents>();

builder.Services.AddAuthorization(AuthorizationPolicies.Configure);
builder.Services.AddAntiforgery(options => options.HeaderName = "X-XSRF-TOKEN");
builder.Services.AddScoped<AntiforgeryEndpointFilter>();

builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("login", context =>
    {
        var permitLimit = context.RequestServices
            .GetRequiredService<IConfiguration>()
            .GetValue<int?>("RateLimiting:Login:PermitLimit") ?? 10;

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/problem+json";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Çok fazla giriş denemesi. Lütfen biraz sonra tekrar deneyin."
            },
            cancellationToken);
    };
});

builder.Services.AddSingleton<DatabaseInitializationState>();
builder.Services.AddScoped<IHealthCheckService>(sp =>
{
    var configuration = sp.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("Default");
    var timeProvider = sp.GetRequiredService<TimeProvider>();
    var initializationState = sp.GetRequiredService<DatabaseInitializationState>();
    return new PostgresHealthCheckService(connectionString, timeProvider, initializationState);
});

var app = builder.Build();

// B-2: ters proxy arkasında gerçek istemci IP'si yalnız güvenilir proxy'lerden gelen
// X-Forwarded-For başlığından alınır; yapılandırma yoksa katman eklenmez.
var forwardedHeaders = ForwardedProxyTrust.FromConfiguration(builder.Configuration);
if (forwardedHeaders is not null)
{
    app.UseForwardedHeaders(forwardedHeaders);
}

app.UseExceptionHandler();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<MustChangePasswordMiddleware>();
app.UseAuthorization();

app.MapGet("/api/health", async (IHealthCheckService healthCheckService, CancellationToken cancellationToken) =>
    {
        var status = await healthCheckService.CheckAsync(cancellationToken);
        if (status.IsHealthy)
        {
            return Results.Ok(new
            {
                status = status.Status,
                timestampUtc = status.TimestampUtc
            });
        }

        if (status.Status == PostgresHealthCheckService.InitializingStatus)
        {
            return Results.Problem(
                title: "Sistem henüz hazır değil.",
                detail: "Veri deposu başlatma işlemi tamamlanmadı.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Problem(
            title: "Sistem geçici olarak kullanılamıyor",
            detail: "Veri deposuna şu anda erişilemiyor.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    })
    .AllowAnonymous();

app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapSafetyCounterEndpoints();
app.MapSignageContentEndpoints();
app.MapSignageAlertEndpoints();
app.MapTrainingEndpoints();
app.MapTrainingMediaEndpoints();
app.MapQuizQuestionEndpoints();
app.MapQuizLiveEndpoints();
app.MapQuizReportEndpoints();
app.MapTrainingReportEndpoints();
app.MapAuditLogEndpoints();
app.MapConsentEndpoints();
app.MapHub<SignageAlertHub>("/hubs/signage");
app.MapHub<TrainingHub>("/hubs/training");
app.MapHub<QuizLiveHub>("/hubs/quiz");

// Geçersiz Signage:Content yapılandırması host başlatılırken (Run öncesi) fırlatılır; ertelenmiş
// kayıt test factory'sinin in-memory config'ini de görür (plan 0004 L-1, plan 0008 H-1).
_ = app.Services.GetRequiredService<SignageContentLimits>();

app.Run();

static long? ReadConfiguredBytes(IConfigurationSection section, string key)
{
    var raw = section[key];
    if (string.IsNullOrWhiteSpace(raw))
    {
        return null;
    }

    if (!long.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var megabytes) || megabytes <= 0)
    {
        throw new InvalidOperationException($"Signage:Content:{key} pozitif bir tam sayı olmalıdır.");
    }

    // Çarpım taşmasın (B-10): aşırı büyük MB değeri pozitif kalır, ardından FromConfigured spec azamisine kırpar.
    var maxMegabytes = long.MaxValue / SignageContentLimits.OneMegabyte;
    return Math.Min(megabytes, maxMegabytes) * SignageContentLimits.OneMegabyte;
}

public partial class Program;
