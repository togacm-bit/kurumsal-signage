using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace KurumsalSignage.Infrastructure.Media;

/// <summary>
/// On-prem LiveKit medya yapılandırması (spec 0035, ADR 0002): tüm alanlar ortam değişkeni /
/// user-secrets ile verilir; repoda sır tutulmaz. Eksik/geçersiz yapılandırmada medya kapalıdır
/// ve mevcut eğitim akışları çalışmaya devam eder.
/// </summary>
public sealed class LiveKitMediaOptions
{
    public const string SectionName = "Training:Media";
    public const int DefaultTokenTtlSeconds = 120;
    public const int MinTokenTtlSeconds = 30;
    public const int MaxTokenTtlSeconds = 600;

    public string Url { get; init; } = string.Empty;

    public string ApiKey { get; init; } = string.Empty;

    public string ApiSecret { get; init; } = string.Empty;

    public int TokenTtlSeconds { get; init; } = DefaultTokenTtlSeconds;

    public bool IsAvailable { get; init; }

    public string? ValidationError { get; init; }

    public static LiveKitMediaOptions FromConfiguration(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var url = section["LiveKitUrl"]?.Trim() ?? string.Empty;
        var apiKey = section["LiveKitApiKey"]?.Trim() ?? string.Empty;
        var apiSecret = section["LiveKitApiSecret"]?.Trim() ?? string.Empty;
        var rawTtl = section["TokenTtlSeconds"]?.Trim();
        var ttl = DefaultTokenTtlSeconds;
        string? error = null;

        if (!string.IsNullOrWhiteSpace(rawTtl))
        {
            if (!int.TryParse(rawTtl, NumberStyles.Integer, CultureInfo.InvariantCulture, out ttl)
                || ttl < MinTokenTtlSeconds
                || ttl > MaxTokenTtlSeconds)
            {
                error = $"Training:Media:TokenTtlSeconds {MinTokenTtlSeconds} ile {MaxTokenTtlSeconds} arasında olmalıdır.";
            }
        }

        if (error is null)
        {
            if (string.IsNullOrWhiteSpace(url)
                || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || (uri.Scheme != "wss" && uri.Scheme != "ws"))
            {
                error = "Training:Media:LiveKitUrl mutlak ws:// veya wss:// adresi olmalıdır.";
            }
            else if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
            {
                error = "Training:Media:LiveKitApiKey ve LiveKitApiSecret zorunludur.";
            }
        }

        return new LiveKitMediaOptions
        {
            Url = url,
            ApiKey = apiKey,
            ApiSecret = apiSecret,
            TokenTtlSeconds = ttl,
            IsAvailable = error is null,
            ValidationError = error
        };
    }
}
