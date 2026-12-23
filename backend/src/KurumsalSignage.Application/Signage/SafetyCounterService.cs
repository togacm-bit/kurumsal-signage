using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage;

/// <summary>
/// Kazasız gün sayacı ve signage ayarlarının uygulama servisi (spec 0003). Yetki kapısı burada,
/// servis düzeyinde zorlanır: mutasyonlar <see cref="Permission.ManageSafetyCounter"/>, ekran
/// payload'u <see cref="Permission.ViewContent"/> ister (plan 0003, 4. adım).
/// </summary>
public sealed class SafetyCounterService
{
    private readonly ISafetyCounterRepository _repository;
    private readonly IWeatherReader _weatherReader;
    private readonly SignageContentService _contentService;
    private readonly SignageAlertService _alertService;
    private readonly SignageBroadcastService _broadcastService;
    private readonly ISignageScreenNotifier _screenNotifier;
    private readonly TimeProvider _clock;

    public SafetyCounterService(
        ISafetyCounterRepository repository,
        IWeatherReader weatherReader,
        SignageContentService contentService,
        SignageAlertService alertService,
        SignageBroadcastService broadcastService,
        ISignageScreenNotifier screenNotifier,
        TimeProvider clock)
    {
        _repository = repository;
        _weatherReader = weatherReader;
        _contentService = contentService;
        _alertService = alertService;
        _broadcastService = broadcastService;
        _screenNotifier = screenNotifier;
        _clock = clock;
    }

    public async Task<ServiceResult<SignageScreenState>> GetScreenStateAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ViewContent))
        {
            return ServiceResult<SignageScreenState>.Failure(SignageErrors.Forbidden());
        }

        var settings = await _repository.FindSettingsAsync(cancellationToken);
        var lastAccident = await _repository.FindLastAccidentDateAsync(cancellationToken);
        var now = _clock.GetUtcNow();

        var days = SafetyCounterCalculator.DaysSinceLastAccident(
            lastAccident,
            settings?.CounterStartDate,
            now);
        var cachedWeather = _weatherReader.GetCurrent();
        var contents = await _contentService.ListActiveForScreenAsync(cancellationToken);
        var alert = await _alertService.GetScreenAlertAsync(cancellationToken);
        var broadcast = await _broadcastService.GetCurrentAsync(actorRole, cancellationToken);

        var state = new SignageScreenState(
            CounterConfigured: days is not null,
            DaysWithoutAccident: days,
            InfoText: settings?.InfoText ?? string.Empty,
            Weather: cachedWeather is null
                ? null
                : new SignageWeather(
                    cachedWeather.Description,
                    cachedWeather.TemperatureC,
                    WeatherDisplayDetails.BuildDetails(
                            cachedWeather,
                            WeatherDisplayDetails.Deserialize(settings?.WeatherDetails))
                        .Select(detail => new SignageWeatherDetail(detail.Key, detail.Label, detail.Value))
                        .ToList()),
            Contents: contents,
            Alert: alert,
            Broadcast: broadcast);

        return ServiceResult<SignageScreenState>.Success(state);
    }

    public async Task<ServiceResult<SignageSettingsState>> GetSettingsAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<SignageSettingsState>.Failure(SignageErrors.Forbidden());
        }

        var settings = await _repository.FindSettingsAsync(cancellationToken);
        return ServiceResult<SignageSettingsState>.Success(
            new SignageSettingsState(settings?.CounterStartDate, settings?.InfoText ?? string.Empty));
    }

    public async Task<ServiceResult<IReadOnlyList<AccidentSummary>>> ListAccidentsAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<IReadOnlyList<AccidentSummary>>.Failure(SignageErrors.Forbidden());
        }

        var records = await _repository.ListAccidentsAsync(cancellationToken);
        var summaries = records
            .Select(record => new AccidentSummary(record.Id, record.Date, record.Description, record.RecordedAtUtc))
            .ToList();

        return ServiceResult<IReadOnlyList<AccidentSummary>>.Success(summaries);
    }

    public async Task<ServiceResult<AccidentSummary>> AddAccidentAsync(
        UserRole actorRole,
        DateOnly date,
        string? description,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<AccidentSummary>.Failure(SignageErrors.Forbidden());
        }

        var trimmedDescription = description?.Trim();
        if (trimmedDescription?.Length > 0 && trimmedDescription.Length > AccidentRecord.DescriptionMaxLength)
        {
            return ServiceResult<AccidentSummary>.Failure(SignageErrors.DescriptionTooLong());
        }

        var today = SafetyCounterCalculator.LocalDate(_clock.GetUtcNow());
        if (date > today)
        {
            return ServiceResult<AccidentSummary>.Failure(SignageErrors.FutureAccidentDate());
        }

        var record = AccidentRecord.Create(
            Guid.NewGuid(),
            date,
            string.IsNullOrEmpty(trimmedDescription) ? null : trimmedDescription,
            _clock.GetUtcNow());
        await _repository.AddAccidentAsync(record, cancellationToken);
        await _repository.SaveChangesAsync(cancellationToken);
        await _screenNotifier.PublishChangedAsync(cancellationToken);

        return ServiceResult<AccidentSummary>.Success(
            new AccidentSummary(record.Id, record.Date, record.Description, record.RecordedAtUtc));
    }

    public async Task<ServiceResult<SignageSettingsState>> UpdateSettingsAsync(
        UserRole actorRole,
        DateOnly? counterStartDate,
        string infoText,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<SignageSettingsState>.Failure(SignageErrors.Forbidden());
        }

        var trimmedInfoText = (infoText ?? string.Empty).Trim();
        if (trimmedInfoText.Length > SignageSettings.InfoTextMaxLength)
        {
            return ServiceResult<SignageSettingsState>.Failure(SignageErrors.InfoTextTooLong());
        }

        if (counterStartDate is not null)
        {
            var today = SafetyCounterCalculator.LocalDate(_clock.GetUtcNow());
            if (counterStartDate > today)
            {
                return ServiceResult<SignageSettingsState>.Failure(SignageErrors.FutureStartDate());
            }
        }

        var settings = await _repository.FindSettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = SignageSettings.Create(counterStartDate, trimmedInfoText);
            _repository.AddSettings(settings);
        }
        else
        {
            settings.Update(counterStartDate, trimmedInfoText);
        }

        await _repository.SaveChangesAsync(cancellationToken);
        await _screenNotifier.PublishChangedAsync(cancellationToken);

        return ServiceResult<SignageSettingsState>.Success(
            new SignageSettingsState(settings.CounterStartDate, settings.InfoText));
    }

    public async Task<ServiceResult<WeatherSettingsState>> GetWeatherSettingsAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<WeatherSettingsState>.Failure(SignageErrors.Forbidden());
        }

        var settings = await _repository.FindSettingsAsync(cancellationToken);
        var stored = WeatherDisplayDetails.Deserialize(settings?.WeatherDetails);
        var details = WeatherDisplayDetails.TryNormalize(stored, out var normalized) ? normalized : [];
        return ServiceResult<WeatherSettingsState>.Success(new WeatherSettingsState(details));
    }

    public async Task<ServiceResult<WeatherSettingsState>> UpdateWeatherSettingsAsync(
        UserRole actorRole,
        IReadOnlyList<string>? details,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<WeatherSettingsState>.Failure(SignageErrors.Forbidden());
        }

        if (!WeatherDisplayDetails.TryNormalize(details, out var normalized))
        {
            return ServiceResult<WeatherSettingsState>.Failure(SignageErrors.InvalidWeatherDetail());
        }

        var settings = await _repository.FindSettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = SignageSettings.Create(null, string.Empty);
            _repository.AddSettings(settings);
        }

        settings.UpdateWeatherDetails(normalized);
        await _repository.SaveChangesAsync(cancellationToken);
        await _screenNotifier.PublishChangedAsync(cancellationToken);

        return ServiceResult<WeatherSettingsState>.Success(new WeatherSettingsState(normalized));
    }
}
