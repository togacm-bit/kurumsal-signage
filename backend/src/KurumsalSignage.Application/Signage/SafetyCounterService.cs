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
    private readonly IGeocodingProvider _geocodingProvider;
    private readonly IWeatherRefreshTrigger _weatherRefreshTrigger;
    private readonly TimeProvider _clock;

    public const int WeatherSearchQueryMinLength = 2;
    public const int WeatherSearchQueryMaxLength = 80;

    public SafetyCounterService(
        ISafetyCounterRepository repository,
        IWeatherReader weatherReader,
        SignageContentService contentService,
        SignageAlertService alertService,
        SignageBroadcastService broadcastService,
        ISignageScreenNotifier screenNotifier,
        IGeocodingProvider geocodingProvider,
        IWeatherRefreshTrigger weatherRefreshTrigger,
        TimeProvider clock)
    {
        _repository = repository;
        _weatherReader = weatherReader;
        _contentService = contentService;
        _alertService = alertService;
        _broadcastService = broadcastService;
        _screenNotifier = screenNotifier;
        _geocodingProvider = geocodingProvider;
        _weatherRefreshTrigger = weatherRefreshTrigger;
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
        return ServiceResult<WeatherSettingsState>.Success(new WeatherSettingsState(details, LocationOf(settings)));
    }

    public async Task<ServiceResult<WeatherSettingsState>> UpdateWeatherSettingsAsync(
        UserRole actorRole,
        IReadOnlyList<string>? details,
        WeatherLocation? location,
        bool locationProvided,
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

        WeatherLocation? normalizedLocation = null;
        if (locationProvided && location is not null)
        {
            if (!TryNormalizeLocation(location, out normalizedLocation))
            {
                return ServiceResult<WeatherSettingsState>.Failure(SignageErrors.InvalidWeatherLocation());
            }
        }

        var settings = await _repository.FindSettingsAsync(cancellationToken);
        if (settings is null)
        {
            settings = SignageSettings.Create(null, string.Empty);
            _repository.AddSettings(settings);
        }

        var previousLocation = LocationOf(settings);
        var locationChanged = locationProvided && !SameLocation(previousLocation, normalizedLocation);

        settings.UpdateWeatherDetails(normalized);
        if (locationProvided)
        {
            if (normalizedLocation is null)
            {
                settings.ClearWeatherLocation();
            }
            else
            {
                settings.UpdateWeatherLocation(
                    normalizedLocation.Name,
                    normalizedLocation.Latitude,
                    normalizedLocation.Longitude);
            }
        }

        await _repository.SaveChangesAsync(cancellationToken);
        if (locationChanged)
        {
            _weatherRefreshTrigger.ClearCache();
        }

        await _screenNotifier.PublishChangedAsync(cancellationToken);
        if (locationChanged)
        {
            _weatherRefreshTrigger.StartLocationChangeRefresh();
        }

        return ServiceResult<WeatherSettingsState>.Success(
            new WeatherSettingsState(normalized, LocationOf(settings)));
    }

    public async Task<ServiceResult<WeatherLocationSearchResponse>> SearchWeatherLocationsAsync(
        UserRole actorRole,
        string? query,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageSafetyCounter))
        {
            return ServiceResult<WeatherLocationSearchResponse>.Failure(SignageErrors.Forbidden());
        }

        var trimmed = query?.Trim();
        if (trimmed is null
            || trimmed.Length < WeatherSearchQueryMinLength
            || trimmed.Length > WeatherSearchQueryMaxLength)
        {
            return ServiceResult<WeatherLocationSearchResponse>.Failure(SignageErrors.InvalidWeatherQuery());
        }

        var results = await _geocodingProvider.SearchAsync(trimmed, cancellationToken);
        if (results is null)
        {
            return ServiceResult<WeatherLocationSearchResponse>.Failure(SignageErrors.WeatherGeocodingUnavailable());
        }

        return ServiceResult<WeatherLocationSearchResponse>.Success(
            new WeatherLocationSearchResponse(results.Take(5).ToList()));
    }

    private static WeatherLocation? LocationOf(SignageSettings? settings)
    {
        if (settings?.WeatherLocationName is null
            || settings.WeatherLatitude is null
            || settings.WeatherLongitude is null)
        {
            return null;
        }

        return new WeatherLocation(
            settings.WeatherLocationName,
            settings.WeatherLatitude.Value,
            settings.WeatherLongitude.Value);
    }

    private static bool TryNormalizeLocation(WeatherLocation location, out WeatherLocation? normalized)
    {
        normalized = null;
        if (location.Name is null)
        {
            return false;
        }

        var trimmed = location.Name.Trim();
        if (trimmed.Length == 0 || trimmed.Length > SignageSettings.WeatherLocationMaxLength)
        {
            return false;
        }

        if (!double.IsFinite(location.Latitude) || location.Latitude < -90 || location.Latitude > 90)
        {
            return false;
        }

        if (!double.IsFinite(location.Longitude) || location.Longitude < -180 || location.Longitude > 180)
        {
            return false;
        }

        normalized = new WeatherLocation(trimmed, location.Latitude, location.Longitude);
        return true;
    }

    private static bool SameLocation(WeatherLocation? first, WeatherLocation? second)
    {
        if (first is null || second is null)
        {
            return first is null && second is null;
        }

        return string.Equals(first.Name, second.Name, StringComparison.Ordinal)
            && first.Latitude.Equals(second.Latitude)
            && first.Longitude.Equals(second.Longitude);
    }
}
