using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using KurumsalSignage.Api.Auth;
using KurumsalSignage.Api.Configuration;
using KurumsalSignage.Api.Endpoints;
using KurumsalSignage.Api.Startup;
using KurumsalSignage.Application.Health;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Identity.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Infrastructure.Health;
using KurumsalSignage.Infrastructure.Identity;
using KurumsalSignage.Infrastructure.Persistence;
using KurumsalSignage.Infrastructure.Weather;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton(provider =>
    BootstrapAdminOptions.FromConfiguration(provider.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton(sp =>
    WeatherOptions.FromConfiguration(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<WeatherCache>();
builder.Services.AddSingleton<IWeatherReader>(sp => sp.GetRequiredService<WeatherCache>());
builder.Services.AddHttpClient(OpenMeteoWeatherProvider.ClientName, client =>
    client.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddSingleton<IWeatherProvider, OpenMeteoWeatherProvider>();
builder.Services.AddSingleton<WeatherRefresher>();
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
builder.Services.AddScoped<SafetyCounterService>();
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

builder.Services.AddScoped<IHealthCheckService>(sp =>
{
    var configuration = sp.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("Default");
    var timeProvider = sp.GetRequiredService<TimeProvider>();
    return new PostgresHealthCheckService(connectionString, timeProvider);
});

var app = builder.Build();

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

        return Results.Problem(
            title: "Sistem geçici olarak kullanılamıyor",
            detail: "Veri deposuna şu anda erişilemiyor.",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    })
    .AllowAnonymous();

app.MapAuthEndpoints();
app.MapUserEndpoints();
app.MapSafetyCounterEndpoints();

app.Run();

public partial class Program;
