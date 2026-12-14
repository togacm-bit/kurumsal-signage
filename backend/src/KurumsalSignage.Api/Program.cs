using KurumsalSignage.Application.Health;
using KurumsalSignage.Infrastructure.Health;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IHealthCheckService>(sp =>
{
    var configuration = sp.GetRequiredService<IConfiguration>();
    var connectionString = configuration.GetConnectionString("Default");
    var timeProvider = sp.GetRequiredService<TimeProvider>();
    return new PostgresHealthCheckService(connectionString, timeProvider);
});

var app = builder.Build();

app.UseExceptionHandler();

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
});

app.Run();

public partial class Program;
