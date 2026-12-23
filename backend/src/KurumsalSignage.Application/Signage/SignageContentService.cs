using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Signage.Abstractions;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Signage;

namespace KurumsalSignage.Application.Signage;

/// <summary>
/// Signage içerik kütüphanesinin uygulama servisi (spec 0006 R-1..R-5, R-7, R-9). Yetki kapısı
/// servis düzeyinde zorlanır: yönetim işlemleri <see cref="Permission.ManageContent"/>, medya
/// dosyası okuma <see cref="Permission.ViewContent"/> ister.
/// </summary>
public sealed class SignageContentService
{
    private const int MaxWriteAttempts = 5;

    private readonly ISignageContentRepository _repository;
    private readonly IContentFileStorage _storage;
    private readonly SignageContentLimits _limits;
    private readonly ISignageScreenNotifier _screenNotifier;
    private readonly TimeProvider _clock;

    public SignageContentService(
        ISignageContentRepository repository,
        IContentFileStorage storage,
        SignageContentLimits limits,
        ISignageScreenNotifier screenNotifier,
        TimeProvider clock)
    {
        _repository = repository;
        _storage = storage;
        _limits = limits;
        _screenNotifier = screenNotifier;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<SignageContentSummary>>> ListAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(SignageErrors.Forbidden());
        }

        var contents = await _repository.ListAsync(cancellationToken);
        return ServiceResult<IReadOnlyList<SignageContentSummary>>.Success(
            contents.Select(ToSummary).ToList());
    }

    public async Task<ServiceResult<SignageContentSummary>> CreateAsync(
        UserRole actorRole,
        SignageContentInput input,
        ContentFileUpload? file,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult<SignageContentSummary>.Failure(SignageErrors.Forbidden());
        }

        var fieldError = ValidateFields(input, out var title, out var body, out var url);
        if (fieldError is not null)
        {
            return ServiceResult<SignageContentSummary>.Failure(fieldError);
        }

        var fileError = await ValidateUploadAsync(input.Type, file, cancellationToken);
        if (fileError is not null)
        {
            return ServiceResult<SignageContentSummary>.Failure(fileError);
        }

        var now = _clock.GetUtcNow();
        var validatedMime = file is null ? null : SignageContentRules.NormalizeMime(file.DeclaredContentType);
        string? storedFileName = null;
        if (file is not null)
        {
            await using var stream = file.OpenReadStream();
            storedFileName = await _storage.SaveAsync(stream, SignageContentRules.ExtensionForMime(validatedMime!), cancellationToken);
        }

        try
        {
            SignageContent? content = null;
            for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
            {
                try
                {
                    var sortOrder = await _repository.GetMaxSortOrderAsync(cancellationToken) + 1;
                    if (content is null)
                    {
                        content = SignageContent.Create(
                            Guid.CreateVersion7(),
                            input.Type,
                            title,
                            body,
                            url,
                            input.DurationSeconds,
                            input.IsActive,
                            sortOrder,
                            now);
                        if (storedFileName is not null)
                        {
                            content.SetMedia(storedFileName, validatedMime!, file!.SizeBytes, now);
                        }
                    }
                    else
                    {
                        content.ChangeSortOrder(sortOrder);
                    }

                    _repository.Add(content);
                    await _repository.SaveChangesAsync(cancellationToken);
                    await _screenNotifier.PublishChangedAsync(cancellationToken);
                    return ServiceResult<SignageContentSummary>.Success(ToSummary(content));
                }
                catch (SignageConflictException)
                {
                    if (attempt < MaxWriteAttempts)
                    {
                        continue;
                    }

                    if (storedFileName is not null)
                    {
                        TryDeleteStoredFile(storedFileName);
                    }

                    return ServiceResult<SignageContentSummary>.Failure(SignageErrors.OperationConflict());
                }
            }

            return ServiceResult<SignageContentSummary>.Failure(SignageErrors.OperationConflict());
        }
        catch
        {
            if (storedFileName is not null)
            {
                TryDeleteStoredFile(storedFileName);
            }

            throw;
        }
    }

    public async Task<ServiceResult<SignageContentSummary>> UpdateAsync(
        UserRole actorRole,
        Guid id,
        SignageContentInput input,
        ContentFileUpload? file,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult<SignageContentSummary>.Failure(SignageErrors.Forbidden());
        }

        var content = await _repository.FindAsync(id, cancellationToken);
        if (content is null)
        {
            return ServiceResult<SignageContentSummary>.Failure(SignageErrors.ContentNotFound());
        }

        if (input.Type != content.Type)
        {
            return ServiceResult<SignageContentSummary>.Failure(SignageErrors.ContentTypeImmutable());
        }

        var fieldError = ValidateFields(input, out var title, out var body, out var url);
        if (fieldError is not null)
        {
            return ServiceResult<SignageContentSummary>.Failure(fieldError);
        }

        if (file is null && SignageContentRules.RequiresFile(content.Type) && content.MediaFileName is null)
        {
            return ServiceResult<SignageContentSummary>.Failure(SignageErrors.FileRequired());
        }

        var fileError = await ValidateUploadAsync(content.Type, file, cancellationToken);
        if (fileError is not null)
        {
            return ServiceResult<SignageContentSummary>.Failure(fileError);
        }

        var now = _clock.GetUtcNow();
        var oldFileName = content.MediaFileName;
        string? newStoredFileName = null;
        string? validatedMime = null;
        if (file is not null)
        {
            validatedMime = SignageContentRules.NormalizeMime(file.DeclaredContentType);
            await using var stream = file.OpenReadStream();
            newStoredFileName = await _storage.SaveAsync(stream, SignageContentRules.ExtensionForMime(validatedMime), cancellationToken);
        }

        try
        {
            content.Update(title, body, url, input.DurationSeconds, input.IsActive, now);
            if (newStoredFileName is not null)
            {
                content.SetMedia(newStoredFileName, validatedMime!, file!.SizeBytes, now);
            }

            await _repository.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            if (newStoredFileName is not null)
            {
                TryDeleteStoredFile(newStoredFileName);
            }

            throw;
        }

        if (newStoredFileName is not null && oldFileName is not null && oldFileName != newStoredFileName)
        {
            TryDeleteStoredFile(oldFileName);
        }

        await _screenNotifier.PublishChangedAsync(cancellationToken);
        return ServiceResult<SignageContentSummary>.Success(ToSummary(content));
    }

    public async Task<ServiceResult> DeleteAsync(
        UserRole actorRole,
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult.Failure(SignageErrors.Forbidden());
        }

        var content = await _repository.FindAsync(id, cancellationToken);
        if (content is null)
        {
            return ServiceResult.Failure(SignageErrors.ContentNotFound());
        }

        var fileName = content.MediaFileName;
        _repository.Remove(content);
        await _repository.SaveChangesAsync(cancellationToken);

        if (fileName is not null)
        {
            TryDeleteStoredFile(fileName);
        }

        await _screenNotifier.PublishChangedAsync(cancellationToken);
        return ServiceResult.Success();
    }

    public async Task<ServiceResult<IReadOnlyList<SignageContentSummary>>> ReorderAsync(
        UserRole actorRole,
        IReadOnlyList<Guid>? orderedIds,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageContent))
        {
            return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(SignageErrors.Forbidden());
        }

        if (orderedIds is null)
        {
            return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(SignageErrors.InvalidContentOrder());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            var contents = await _repository.ListAsync(cancellationToken);
            if (orderedIds.Count != contents.Count
                || orderedIds.Distinct().Count() != orderedIds.Count)
            {
                return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(SignageErrors.InvalidContentOrder());
            }

            var byId = contents.ToDictionary(content => content.Id);
            var ordered = new List<SignageContent>(contents.Count);
            foreach (var id in orderedIds)
            {
                if (!byId.TryGetValue(id, out var content))
                {
                    return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(SignageErrors.InvalidContentOrder());
                }

                ordered.Add(content);
            }

            try
            {
                await _repository.ReorderAsync(ordered, cancellationToken);
                await _screenNotifier.PublishChangedAsync(cancellationToken);
                return ServiceResult<IReadOnlyList<SignageContentSummary>>.Success(
                    ordered.Select(ToSummary).ToList());
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(
                        SignageErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<IReadOnlyList<SignageContentSummary>>.Failure(SignageErrors.OperationConflict());
    }

    public async Task<ServiceResult<ContentFileDownload>> OpenFileAsync(
        UserRole actorRole,
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ViewContent))
        {
            return ServiceResult<ContentFileDownload>.Failure(SignageErrors.Forbidden());
        }

        var content = await _repository.FindAsync(id, cancellationToken);
        if (content?.MediaFileName is null || content.MediaContentType is null)
        {
            return ServiceResult<ContentFileDownload>.Failure(SignageErrors.ContentNotFound());
        }

        var stream = _storage.OpenRead(content.MediaFileName);
        if (stream is null)
        {
            return ServiceResult<ContentFileDownload>.Failure(SignageErrors.ContentNotFound());
        }

        return ServiceResult<ContentFileDownload>.Success(
            new ContentFileDownload(stream, content.MediaContentType, content.MediaSizeBytes ?? 0));
    }

    /// <summary>Ekran payload'u için aktif içerikler (çağıran ekran yetkisini zaten doğrulamıştır).</summary>
    public async Task<IReadOnlyList<SignageScreenContent>> ListActiveForScreenAsync(CancellationToken cancellationToken)
    {
        var contents = await _repository.ListActiveAsync(cancellationToken);
        return contents
            .Select(content => new SignageScreenContent(
                content.Id,
                content.Type,
                content.Title,
                content.Body,
                content.Url,
                content.DurationSeconds,
                content.MediaFileName is null ? null : SignageContentUrls.File(content.Id)))
            .ToList();
    }

    private async Task<ServiceError?> ValidateUploadAsync(
        SignageContentType contentType,
        ContentFileUpload? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return SignageContentRules.RequiresFile(contentType) ? SignageErrors.FileRequired() : null;
        }

        if (!SignageContentRules.AllowsFile(contentType))
        {
            return SignageErrors.FileNotAllowed();
        }

        var maxBytes = _limits.MaxFileBytes(contentType);
        if (!SignageContentRules.IsAllowedMime(contentType, file.DeclaredContentType))
        {
            return SignageErrors.UnsupportedFileType();
        }

        if (file.SizeBytes <= 0)
        {
            return SignageErrors.FileEmpty();
        }

        if (file.SizeBytes > maxBytes)
        {
            return SignageErrors.FileTooLarge(maxBytes);
        }

        var prefix = new byte[SignageContentRules.SignaturePrefixLength];
        int read;
        await using (var stream = file.OpenReadStream())
        {
            read = await ReadPrefixAsync(stream, prefix, cancellationToken);
        }

        var result = SignageContentRules.ValidateFile(
            contentType,
            file.DeclaredContentType,
            file.SizeBytes,
            prefix.AsSpan(0, read),
            _limits);
        return result.Error switch
        {
            ContentFileError.None => null,
            ContentFileError.FileNotAllowed => SignageErrors.FileNotAllowed(),
            ContentFileError.UnsupportedMime => SignageErrors.UnsupportedFileType(),
            ContentFileError.EmptyFile => SignageErrors.FileEmpty(),
            ContentFileError.TooLarge => SignageErrors.FileTooLarge(result.MaxBytes),
            ContentFileError.SignatureMismatch => SignageErrors.FileSignatureMismatch(),
            _ => SignageErrors.UnsupportedFileType()
        };
    }

    private static ServiceError? ValidateFields(
        SignageContentInput input,
        out string title,
        out string? body,
        out string? url)
    {
        title = (input.Title ?? string.Empty).Trim();
        body = null;
        url = null;

        if (title.Length == 0)
        {
            return SignageErrors.TitleRequired();
        }

        if (title.Length > SignageContent.TitleMaxLength)
        {
            return SignageErrors.TitleTooLong();
        }

        if (SignageContentRules.RequiresBody(input.Type))
        {
            var trimmedBody = (input.Body ?? string.Empty).Trim();
            if (trimmedBody.Length == 0)
            {
                return SignageErrors.BodyRequired();
            }

            if (trimmedBody.Length > SignageContent.BodyMaxLength)
            {
                return SignageErrors.BodyTooLong();
            }

            body = trimmedBody;
        }

        if (SignageContentRules.RequiresUrl(input.Type))
        {
            var trimmedUrl = (input.Url ?? string.Empty).Trim();
            if (trimmedUrl.Length == 0)
            {
                return SignageErrors.UrlRequired();
            }

            if (trimmedUrl.Length > SignageContent.UrlMaxLength)
            {
                return SignageErrors.UrlTooLong();
            }

            if (!SignageContentRules.IsValidWebUrl(trimmedUrl))
            {
                return SignageErrors.UrlInvalid();
            }

            url = trimmedUrl;
        }

        if (!SignageContentRules.IsValidDuration(input.DurationSeconds))
        {
            return SignageErrors.InvalidDuration();
        }

        return null;
    }

    private static async Task<int> ReadPrefixAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private void TryDeleteStoredFile(string fileName)
    {
        try
        {
            _storage.Delete(fileName);
        }
        catch (IOException)
        {
            // Yetim dosya erişilemez durumdadır; veritabanı kaydı zaten günceldir.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static SignageContentSummary ToSummary(SignageContent content) =>
        new(
            content.Id,
            content.Type,
            content.Title,
            content.Body,
            content.Url,
            content.DurationSeconds,
            content.IsActive,
            content.SortOrder,
            content.MediaFileName is null ? null : SignageContentUrls.File(content.Id),
            content.MediaContentType,
            content.MediaSizeBytes,
            content.UpdatedAtUtc);
}
