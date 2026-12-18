using System.Globalization;
using KurumsalSignage.Application.Identity;
using KurumsalSignage.Application.Quiz.Abstractions;
using KurumsalSignage.Application.Signage;
using KurumsalSignage.Domain.Identity;
using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.Application.Quiz;

/// <summary>
/// Soru bankası yönetimi ve Excel içe aktarma (spec 0010 R-1..R-5). Yetki kapısı servis
/// düzeyinde zorlanır: tüm işlemler <see cref="Permission.ManageQuiz"/> ister (Admin, SafetySpecialist).
/// </summary>
public sealed class QuizQuestionService
{
    private const int MaxWriteAttempts = 5;
    private static readonly byte[] XlsxSignature = [0x50, 0x4B, 0x03, 0x04];

    private readonly IQuizQuestionRepository _repository;
    private readonly IQuizWorkbook _workbook;
    private readonly TimeProvider _clock;

    public QuizQuestionService(
        IQuizQuestionRepository repository,
        IQuizWorkbook workbook,
        TimeProvider clock)
    {
        _repository = repository;
        _workbook = workbook;
        _clock = clock;
    }

    public async Task<ServiceResult<IReadOnlyList<QuizQuestionView>>> ListAsync(
        UserRole actorRole,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageQuiz))
        {
            return ServiceResult<IReadOnlyList<QuizQuestionView>>.Failure(QuizErrors.Forbidden());
        }

        var questions = await _repository.ListAsync(cancellationToken);
        return ServiceResult<IReadOnlyList<QuizQuestionView>>.Success(
            questions.Select(ToView).ToList());
    }

    public async Task<ServiceResult<QuizQuestionView>> CreateAsync(
        UserRole actorRole,
        QuizQuestionInput input,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageQuiz))
        {
            return ServiceResult<QuizQuestionView>.Failure(QuizErrors.Forbidden());
        }

        var error = ValidateInput(input, out var text, out var options, out var correctIndex, out var duration);
        if (error is not null)
        {
            return ServiceResult<QuizQuestionView>.Failure(error);
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var now = _clock.GetUtcNow().ToUniversalTime();
                var question = QuizQuestion.Create(text, options, correctIndex, duration, now);
                _repository.Add(question);
                await _repository.SaveChangesAsync(cancellationToken);
                return ServiceResult<QuizQuestionView>.Success(ToView(question));
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizQuestionView>.Failure(QuizErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizQuestionView>.Failure(QuizErrors.OperationConflict());
    }

    public async Task<ServiceResult<QuizQuestionView>> UpdateAsync(
        UserRole actorRole,
        Guid id,
        QuizQuestionInput input,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageQuiz))
        {
            return ServiceResult<QuizQuestionView>.Failure(QuizErrors.Forbidden());
        }

        var error = ValidateInput(input, out var text, out var options, out var correctIndex, out var duration);
        if (error is not null)
        {
            return ServiceResult<QuizQuestionView>.Failure(error);
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var question = await _repository.FindAsync(id, cancellationToken);
                if (question is null)
                {
                    return ServiceResult<QuizQuestionView>.Failure(QuizErrors.QuestionNotFound());
                }

                question.Update(text, options, correctIndex, duration, _clock.GetUtcNow().ToUniversalTime());
                await _repository.SaveChangesAsync(cancellationToken);
                return ServiceResult<QuizQuestionView>.Success(ToView(question));
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult<QuizQuestionView>.Failure(QuizErrors.OperationConflict());
                }
            }
        }

        return ServiceResult<QuizQuestionView>.Failure(QuizErrors.OperationConflict());
    }

    public async Task<ServiceResult> DeleteAsync(
        UserRole actorRole,
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageQuiz))
        {
            return ServiceResult.Failure(QuizErrors.Forbidden());
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var question = await _repository.FindAsync(id, cancellationToken);
                if (question is null)
                {
                    return ServiceResult.Failure(QuizErrors.QuestionNotFound());
                }

                _repository.Remove(question);
                await _repository.SaveChangesAsync(cancellationToken);
                return ServiceResult.Success();
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return ServiceResult.Failure(QuizErrors.OperationConflict());
                }
            }
        }

        return ServiceResult.Failure(QuizErrors.OperationConflict());
    }

    public ServiceResult<byte[]> GetTemplate(UserRole actorRole)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageQuiz))
        {
            return ServiceResult<byte[]>.Failure(QuizErrors.Forbidden());
        }

        return ServiceResult<byte[]>.Success(_workbook.CreateTemplate());
    }

    public async Task<QuizImportOutcome> ImportAsync(
        UserRole actorRole,
        QuizFileUpload? file,
        CancellationToken cancellationToken)
    {
        if (!RolePermissions.Has(actorRole, Permission.ManageQuiz))
        {
            return QuizImportOutcome.Failure(QuizErrors.Forbidden());
        }

        if (file is null)
        {
            return QuizImportOutcome.Failure(QuizErrors.FileRequired());
        }

        var declaredType = (file.DeclaredContentType ?? string.Empty).Trim().ToLowerInvariant();
        if (declaredType != QuizQuestionRules.ExcelContentType)
        {
            return QuizImportOutcome.Failure(QuizErrors.FileType());
        }

        if (file.SizeBytes <= 0)
        {
            return QuizImportOutcome.Failure(QuizErrors.FileEmpty());
        }

        if (file.SizeBytes > QuizQuestionRules.ImportMaxBytes)
        {
            return QuizImportOutcome.Failure(QuizErrors.FileTooLarge());
        }

        byte[] content;
        try
        {
            await using var stream = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            content = buffer.ToArray();
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            return QuizImportOutcome.Failure(QuizErrors.FileInvalid());
        }

        if (content.Length <= XlsxSignature.Length
            || !content.AsSpan(0, XlsxSignature.Length).SequenceEqual(XlsxSignature))
        {
            return QuizImportOutcome.Failure(QuizErrors.FileType());
        }

        var readResult = _workbook.Read(new MemoryStream(content, writable: false));
        switch (readResult.Status)
        {
            case QuizWorkbookStatus.InvalidWorkbook:
                return QuizImportOutcome.Failure(QuizErrors.FileInvalid());
            case QuizWorkbookStatus.InvalidHeaders:
                return QuizImportOutcome.Failure(QuizErrors.InvalidHeaders());
            case QuizWorkbookStatus.TooManyRows:
                return QuizImportOutcome.Failure(QuizErrors.TooManyRows());
        }

        if (readResult.Rows.Count > QuizQuestionRules.ImportMaxRows)
        {
            return QuizImportOutcome.Failure(QuizErrors.TooManyRows());
        }

        if (readResult.Rows.Count == 0)
        {
            return QuizImportOutcome.Failure(QuizErrors.NoRows());
        }

        var parsedRows = new List<(string Text, IReadOnlyList<string> Options, int CorrectIndex, int? Duration)>();
        var rowErrors = new List<QuizImportRowError>();
        foreach (var row in readResult.Rows)
        {
            var (parsed, messages) = ValidateRow(row);
            if (parsed is null)
            {
                rowErrors.Add(new QuizImportRowError(row.RowNumber, messages));
            }
            else
            {
                parsedRows.Add(parsed.Value);
            }
        }

        if (rowErrors.Count > 0)
        {
            return QuizImportOutcome.InvalidRows(rowErrors);
        }

        for (var attempt = 1; attempt <= MaxWriteAttempts; attempt++)
        {
            try
            {
                var now = _clock.GetUtcNow().ToUniversalTime();
                foreach (var row in parsedRows)
                {
                    var question = QuizQuestion.Create(row.Text, row.Options, row.CorrectIndex, row.Duration, now);
                    _repository.Add(question);
                }

                await _repository.SaveChangesAsync(cancellationToken);
                return QuizImportOutcome.Success(parsedRows.Count);
            }
            catch (SignageConflictException)
            {
                if (attempt == MaxWriteAttempts)
                {
                    return QuizImportOutcome.Failure(QuizErrors.OperationConflict());
                }
            }
        }

        return QuizImportOutcome.Failure(QuizErrors.OperationConflict());
    }

    private static ServiceError? ValidateInput(
        QuizQuestionInput input,
        out string text,
        out IReadOnlyList<string> options,
        out int correctIndex,
        out int? durationSeconds)
    {
        text = (input.Text ?? string.Empty).Trim();
        options = [];
        correctIndex = -1;
        durationSeconds = input.DurationSeconds;

        if (text.Length == 0)
        {
            return QuizErrors.TextRequired();
        }

        if (text.Length > QuizQuestion.TextMaxLength)
        {
            return QuizErrors.TextTooLong();
        }

        var trimmed = (input.Options ?? [])
            .Select(option => (option ?? string.Empty).Trim())
            .ToList();
        while (trimmed.Count > 0 && trimmed[^1].Length == 0)
        {
            trimmed.RemoveAt(trimmed.Count - 1);
        }

        if (trimmed.Count is < QuizQuestion.MinOptions or > QuizQuestion.MaxOptions)
        {
            return QuizErrors.InvalidOptionCount();
        }

        if (trimmed.Any(option => option.Length == 0))
        {
            return QuizErrors.OptionEmpty();
        }

        if (trimmed.Any(option => option.Length > QuizQuestion.OptionMaxLength))
        {
            return QuizErrors.OptionTooLong();
        }

        if (!QuizQuestion.TryParseAnswerLetter(input.CorrectAnswer, out correctIndex)
            || correctIndex >= trimmed.Count)
        {
            return QuizErrors.InvalidCorrectAnswer();
        }

        if (durationSeconds is not null
            && durationSeconds is < QuizQuestion.MinDurationSeconds or > QuizQuestion.MaxDurationSeconds)
        {
            return QuizErrors.InvalidDuration();
        }

        options = trimmed;
        return null;
    }

    private static ((string Text, IReadOnlyList<string> Options, int CorrectIndex, int? Duration)? Parsed, IReadOnlyList<string> Messages) ValidateRow(
        QuizWorkbookRow row)
    {
        var messages = new List<string>();
        var text = (row.Text ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            messages.Add(QuizErrors.TextRequired().Message);
        }
        else if (text.Length > QuizQuestion.TextMaxLength)
        {
            messages.Add(QuizErrors.TextTooLong().Message);
        }

        var rawOptions = new[]
        {
            row.OptionA, row.OptionB, row.OptionC, row.OptionD, row.OptionE, row.OptionF
        }.Select(option => (option ?? string.Empty).Trim()).ToList();
        while (rawOptions.Count > 0 && rawOptions[^1].Length == 0)
        {
            rawOptions.RemoveAt(rawOptions.Count - 1);
        }

        if (rawOptions.Count is < QuizQuestion.MinOptions or > QuizQuestion.MaxOptions)
        {
            messages.Add(QuizErrors.InvalidOptionCount().Message);
        }
        else if (rawOptions.Any(option => option.Length == 0))
        {
            messages.Add(QuizErrors.OptionEmpty().Message);
        }

        if (rawOptions.Any(option => option.Length > QuizQuestion.OptionMaxLength))
        {
            messages.Add(QuizErrors.OptionTooLong().Message);
        }

        var hasValidAnswer = QuizQuestion.TryParseAnswerLetter(row.CorrectAnswer, out var correctIndex)
            && correctIndex < rawOptions.Count
            && rawOptions[correctIndex].Length > 0;
        if (!hasValidAnswer)
        {
            messages.Add(QuizErrors.InvalidCorrectAnswer().Message);
        }

        int? duration = null;
        var durationRaw = (row.Duration ?? string.Empty).Trim();
        if (durationRaw.Length > 0)
        {
            if (int.TryParse(durationRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedDuration)
                && parsedDuration is >= QuizQuestion.MinDurationSeconds and <= QuizQuestion.MaxDurationSeconds)
            {
                duration = parsedDuration;
            }
            else
            {
                messages.Add(QuizErrors.InvalidDuration().Message);
            }
        }

        if (messages.Count > 0 || !hasValidAnswer)
        {
            return (null, messages);
        }

        return ((text, rawOptions, correctIndex, duration), messages);
    }

    private static QuizQuestionView ToView(QuizQuestion question) =>
        new(
            question.Id,
            question.Text,
            question.OptionTexts,
            question.CorrectAnswerLetter,
            question.DurationSeconds);
}
