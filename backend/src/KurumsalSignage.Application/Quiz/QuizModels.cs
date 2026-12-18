using KurumsalSignage.Application.Identity;

namespace KurumsalSignage.Application.Quiz;

/// <summary>Quiz Excel yüklemesi: Application katmanı Signage tiplerine bağımlı olmadan akış açar.</summary>
public sealed record QuizFileUpload(
    Func<Stream> OpenReadStream,
    long SizeBytes,
    string? DeclaredContentType);

public sealed record QuizQuestionView(
    Guid Id,
    string Text,
    IReadOnlyList<string> Options,
    string CorrectAnswer,
    int DurationSeconds);

public sealed record QuizQuestionInput(
    string? Text,
    IReadOnlyList<string?>? Options,
    string? CorrectAnswer,
    int? DurationSeconds);

public sealed record QuizImportResponse(int ImportedCount);

public sealed record QuizImportRowError(int RowNumber, IReadOnlyList<string> Messages);

public sealed record QuizImportOutcome(
    bool Succeeded,
    int ImportedCount,
    ServiceError? Error,
    IReadOnlyList<QuizImportRowError> RowErrors)
{
    public static QuizImportOutcome Success(int importedCount) => new(true, importedCount, null, []);

    public static QuizImportOutcome Failure(ServiceError error) => new(false, 0, error, []);

    public static QuizImportOutcome InvalidRows(IReadOnlyList<QuizImportRowError> rowErrors) =>
        new(false, 0, null, rowErrors);
}

public static class QuizQuestionRules
{
    public const long ImportMaxBytes = 5 * 1024 * 1024;
    public const int ImportMaxRows = 500;
    public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string TemplateFileName = "soru-bankasi-sablonu.xlsx";
}

public static class QuizErrors
{
    public static ServiceError Forbidden() =>
        new("forbidden", "Bu işlem için yetkiniz yok.");

    public static ServiceError TextRequired() =>
        new("quiz_text_required", "Soru metni zorunludur.");

    public static ServiceError TextTooLong() =>
        new("quiz_text_too_long", "Soru metni en fazla 500 karakter olabilir.");

    public static ServiceError InvalidOptionCount() =>
        new("quiz_option_count", "Soru 2 ile 6 arasında seçenek içermelidir.");

    public static ServiceError OptionEmpty() =>
        new("quiz_option_empty", "Seçenekler boşluk bırakılmadan doldurulmalıdır.");

    public static ServiceError OptionTooLong() =>
        new("quiz_option_too_long", "Seçenek en fazla 200 karakter olabilir.");

    public static ServiceError InvalidCorrectAnswer() =>
        new("quiz_correct_answer", "Doğru cevap dolu seçeneklerden biri olmalıdır (A–F).");

    public static ServiceError InvalidDuration() =>
        new("quiz_duration_invalid", "Süre 5 ile 120 saniye arasında tam sayı olmalıdır.");

    public static ServiceError QuestionNotFound() =>
        new("quiz_question_not_found", "Soru bulunamadı.");

    public static ServiceError FileRequired() =>
        new("quiz_import_file_required", "Excel dosyası seçmelisiniz.");

    public static ServiceError FileEmpty() =>
        new("quiz_import_file_empty", "Dosya boş görünüyor.");

    public static ServiceError FileTooLarge() =>
        new("quiz_import_file_too_large", "Dosya boyutu çok büyük. En fazla 5 MB yükleyebilirsiniz.");

    public static ServiceError FileType() =>
        new("quiz_import_file_type", "Yalnız Excel (.xlsx) dosyaları yükleyebilirsiniz.");

    public static ServiceError FileInvalid() =>
        new("quiz_import_file_invalid", "Dosya geçerli bir Excel (.xlsx) çalışma kitabı değil.");

    public static ServiceError InvalidHeaders() =>
        new("quiz_import_headers_invalid", "Excel başlıkları şablonla uyuşmuyor. Lütfen hazır şablonu kullanın.");

    public static ServiceError NoRows() =>
        new("quiz_import_no_rows", "Dosyada soru satırı bulunamadı.");

    public static ServiceError TooManyRows() =>
        new("quiz_import_too_many_rows", "En fazla 500 soru içe aktarılabilir.");

    public static ServiceError OperationConflict() =>
        new("operation_conflict", "İşlem yoğunluğu nedeniyle tamamlanamadı, lütfen tekrar deneyin.");
}
