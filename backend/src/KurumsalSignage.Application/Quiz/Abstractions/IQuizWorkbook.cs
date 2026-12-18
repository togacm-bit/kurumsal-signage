namespace KurumsalSignage.Application.Quiz.Abstractions;

public enum QuizWorkbookStatus
{
    Ok,
    InvalidWorkbook,
    InvalidHeaders,
    TooManyRows
}

public sealed record QuizWorkbookRow(
    int RowNumber,
    string? Text,
    string? OptionA,
    string? OptionB,
    string? OptionC,
    string? OptionD,
    string? OptionE,
    string? OptionF,
    string? CorrectAnswer,
    string? Duration);

public sealed record QuizWorkbookReadResult(QuizWorkbookStatus Status, IReadOnlyList<QuizWorkbookRow> Rows);

/// <summary>Excel (.xlsx) şablonu üretme ve soru çalışma kitabı okuma soyutlaması (spec 0010 R-3).</summary>
public interface IQuizWorkbook
{
    byte[] CreateTemplate();

    QuizWorkbookReadResult Read(Stream content);
}
