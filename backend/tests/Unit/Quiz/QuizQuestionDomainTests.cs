using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.UnitTests.Quiz;

public sealed class QuizQuestionDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Question_ValidatesBoundsAndOptionRules()
    {
        Assert.Equal(500, QuizQuestion.TextMaxLength);
        Assert.Equal(200, QuizQuestion.OptionMaxLength);
        Assert.Equal(2, QuizQuestion.MinOptions);
        Assert.Equal(6, QuizQuestion.MaxOptions);
        Assert.Equal(5, QuizQuestion.MinDurationSeconds);
        Assert.Equal(120, QuizQuestion.MaxDurationSeconds);
        Assert.Equal(20, QuizQuestion.DefaultDurationSeconds);

        // Varsayılan süre ve sınır seçenek sayıları.
        var defaults = QuizQuestion.Create("Basit soru", ["Evet", "Hayır"], 1, null, Now);
        Assert.Equal(QuizQuestion.DefaultDurationSeconds, defaults.DurationSeconds);
        Assert.Equal("B", defaults.CorrectAnswerLetter);
        Assert.Equal(["Evet", "Hayır"], defaults.OptionTexts);
        Assert.Equal(Now, defaults.CreatedAtUtc);
        Assert.Equal(Now, defaults.UpdatedAtUtc);
        Assert.NotEqual(Guid.Empty, defaults.Id);

        // Sınır değerler kabul edilir: 500 metin, 6 seçenek × 200, süre 5 ve 120.
        var maxOptions = Enumerable.Range(0, 6).Select(index => new string((char)('A' + index), 200)).ToList();
        var minimum = QuizQuestion.Create(new string('S', 500), maxOptions, 0, 5, Now);
        Assert.Equal(6, minimum.Options.Count);
        Assert.Equal("A", minimum.CorrectAnswerLetter);
        Assert.Equal(5, minimum.DurationSeconds);
        var maximum = QuizQuestion.Create("Süre üst sınır", maxOptions, 5, 120, Now);
        Assert.Equal("F", maximum.CorrectAnswerLetter);
        Assert.Equal(120, maximum.DurationSeconds);

        // Harf yardımcıları büyük/küçük harf duyarsız ve A–F ile sınırlıdır.
        Assert.True(QuizQuestion.TryParseAnswerLetter(" a ", out var first));
        Assert.Equal(0, first);
        Assert.True(QuizQuestion.TryParseAnswerLetter("F", out var last));
        Assert.Equal(5, last);
        Assert.False(QuizQuestion.TryParseAnswerLetter("G", out _));
        Assert.False(QuizQuestion.TryParseAnswerLetter("", out _));
        Assert.False(QuizQuestion.TryParseAnswerLetter(null, out _));
        Assert.Equal("C", QuizQuestion.LetterFor(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizQuestion.LetterFor(6));

        // Geçersiz alanlar reddedilir.
        Assert.Throws<ArgumentException>(() => QuizQuestion.Create(string.Empty, ["A", "B"], 0, 20, Now));
        Assert.Throws<ArgumentException>(() => QuizQuestion.Create(new string('S', 501), ["A", "B"], 0, 20, Now));
        Assert.Throws<ArgumentException>(() => QuizQuestion.Create("Soru", ["Yalnız"], 0, 20, Now));
        Assert.Throws<ArgumentException>(() => QuizQuestion.Create("Soru", maxOptions.Append("Yedinci").ToList(), 0, 20, Now));
        Assert.Throws<ArgumentException>(() => QuizQuestion.Create("Soru", ["A", string.Empty], 0, 20, Now));
        Assert.Throws<ArgumentException>(() => QuizQuestion.Create("Soru", ["A", new string('B', 201)], 0, 20, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizQuestion.Create("Soru", ["A", "B"], -1, 20, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizQuestion.Create("Soru", ["A", "B"], 2, 20, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizQuestion.Create("Soru", ["A", "B"], 0, 4, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizQuestion.Create("Soru", ["A", "B"], 0, 121, Now));
    }

    [Fact]
    public void Question_UpdateReplacesOptionsAndKeepsIdentity()
    {
        var question = QuizQuestion.Create("İlk metin", ["A seçeneği", "B seçeneği", "C seçeneği"], 0, 30, Now);
        var id = question.Id;
        var updatedAt = Now.AddMinutes(5);

        question.Update("Güncel metin", ["Yeni 1", "Yeni 2"], 1, 45, updatedAt);

        Assert.Equal(id, question.Id);
        Assert.Equal("Güncel metin", question.Text);
        Assert.Equal(["Yeni 1", "Yeni 2"], question.OptionTexts);
        Assert.Equal(2, question.Options.Count);
        Assert.Equal("B", question.CorrectAnswerLetter);
        Assert.Equal(45, question.DurationSeconds);
        Assert.Equal(Now, question.CreatedAtUtc);
        Assert.Equal(updatedAt, question.UpdatedAtUtc);

        // Güncelleme de aynı doğrulamalardan geçer.
        Assert.Throws<ArgumentException>(() => question.Update(string.Empty, ["X", "Y"], 0, 20, updatedAt));
        Assert.Throws<ArgumentException>(() => question.Update("Metin", ["X"], 0, 20, updatedAt));
        Assert.Throws<ArgumentOutOfRangeException>(() => question.Update("Metin", ["X", "Y"], 0, 121, updatedAt));
    }
}
