using KurumsalSignage.Domain.Quiz;

namespace KurumsalSignage.UnitTests.Quiz;

public sealed class QuizLiveDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static QuizLiveQuestionSnapshot Snapshot(
        string text = "Soru",
        int correct = 0,
        int duration = 20,
        params string[] options)
    {
        var effectiveOptions = options.Length == 0 ? ["Evet", "Hayır"] : options;
        return new QuizLiveQuestionSnapshot(Guid.CreateVersion7(), text, effectiveOptions, correct, duration);
    }

    private static QuizLiveSession StartTwoQuestions(params int[] durations)
    {
        var firstDuration = durations.Length > 0 ? durations[0] : 20;
        var secondDuration = durations.Length > 1 ? durations[1] : 30;
        return QuizLiveSession.Start(
            new[]
            {
                Snapshot("Birinci soru", 1, firstDuration, "A", "B", "C"),
                Snapshot("İkinci soru", 0, secondDuration, "Evet", "Hayır")
            },
            Now);
    }

    [Fact]
    public void Session_ValidatesSelectionAndSnapshot()
    {
        Assert.Throws<ArgumentNullException>(() => QuizLiveSession.Start(null!, Now));
        Assert.Throws<ArgumentException>(() => QuizLiveSession.Start([], Now));
        Assert.Throws<ArgumentException>(() => QuizLiveSession.Start(
            Enumerable.Range(0, 51).Select(index => Snapshot($"Soru {index}")).ToList(),
            Now));

        var duplicateId = Guid.CreateVersion7();
        Assert.Throws<ArgumentException>(() => QuizLiveSession.Start(
            [
                new QuizLiveQuestionSnapshot(duplicateId, "Bir", ["A", "B"], 0, 20),
                new QuizLiveQuestionSnapshot(duplicateId, "İki", ["A", "B"], 0, 20)
            ],
            Now));

        Assert.Throws<ArgumentException>(() => QuizLiveSession.Start(
            [Snapshot(new string('S', 501))], Now));
        Assert.Throws<ArgumentException>(() => QuizLiveSession.Start(
            [Snapshot(options: ["Yalnız"])], Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizLiveSession.Start(
            [Snapshot(correct: 2)], Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizLiveSession.Start(
            [Snapshot(duration: 4)], Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizLiveSession.Start(
            [Snapshot(duration: 121)], Now));

        var options = new List<string> { "Birinci", "İkinci", "Üçüncü" };
        var session = QuizLiveSession.Start(
            [
                new QuizLiveQuestionSnapshot(Guid.CreateVersion7(), "Sıralı soru", options, 2, 45),
                Snapshot("İkinci sıra", 0, 30, "Evet", "Hayır")
            ],
            Now);
        options[0] = "Sonradan değişti";

        Assert.True(session.IsActive);
        Assert.Equal(Now, session.StartedAtUtc);
        Assert.Equal([1, 2], session.Questions.Select(question => question.Order).ToList());
        Assert.Equal(["Birinci", "İkinci", "Üçüncü"], session.Questions[0].OptionTexts);
        Assert.Equal("C", session.Questions[0].CorrectAnswerLetter);
        Assert.Equal(45, session.Questions[0].DurationSeconds);
        Assert.Equal(Now, session.Questions[0].OpenedAtUtc);
        Assert.Null(session.Questions[1].OpenedAtUtc);
        Assert.Equal(1, session.CurrentQuestion!.Order);
    }

    [Fact]
    public void Session_QuestionLifecycleAndTimingAreServerSide()
    {
        var session = StartTwoQuestions(20, 30);
        var first = session.Questions[0];

        Assert.True(session.IsQuestionOpen(Now));
        Assert.Equal(20, first.RemainingSeconds(Now));
        Assert.Equal(15, first.RemainingSeconds(Now.AddSeconds(5.2)));
        Assert.Equal(1, first.RemainingSeconds(Now.AddSeconds(19)));
        Assert.False(session.IsQuestionOpen(Now.AddSeconds(20)));
        Assert.Equal(0, first.RemainingSeconds(Now.AddSeconds(20)));

        // Süresi dolmamış açık soru varken sonraki soruya geçilemez.
        Assert.Throws<InvalidOperationException>(() => session.OpenNext(Now.AddSeconds(19)));
        Assert.Equal(1, session.CurrentQuestion!.Order);

        // Süresi geçmiş soru kapalı sayılır; OpenNext onu kapatıp sıradakini açar.
        session.OpenNext(Now.AddSeconds(20));
        Assert.Equal(Now.AddSeconds(20), first.ClosedAtUtc);
        Assert.Equal(2, session.CurrentQuestion!.Order);
        Assert.Equal(Now.AddSeconds(20), session.Questions[1].OpenedAtUtc);
        Assert.True(session.IsQuestionOpen(Now.AddSeconds(21)));
        Assert.Equal(29, session.Questions[1].RemainingSeconds(Now.AddSeconds(21)));
        Assert.Throws<InvalidOperationException>(() => session.OpenNext(Now.AddSeconds(21)));

        // Erken kapatma sonrası sonraki soru açılabilir ve son sorudan sonra sıra yoktur.
        session.CloseQuestion(Now.AddSeconds(25));
        Assert.Equal(Now.AddSeconds(25), session.Questions[1].ClosedAtUtc);
        Assert.False(session.IsQuestionOpen(Now.AddSeconds(25)));
        Assert.Throws<InvalidOperationException>(() => session.CloseQuestion(Now.AddSeconds(25)));
        Assert.Throws<InvalidOperationException>(() => session.OpenNext(Now.AddSeconds(26)));

        session.End(Now.AddSeconds(27));
        Assert.False(session.IsActive);
        Assert.Equal(Now.AddSeconds(27), session.EndedAtUtc);
        Assert.Throws<InvalidOperationException>(() => session.End(Now.AddSeconds(28)));
        Assert.Throws<InvalidOperationException>(() => session.CloseQuestion(Now.AddSeconds(28)));
        Assert.Throws<InvalidOperationException>(() => session.OpenNext(Now.AddSeconds(28)));

        // Sınav bitirilince açık soru kapanır.
        var endingSession = StartTwoQuestions();
        endingSession.End(Now.AddSeconds(5));
        Assert.Equal(Now.AddSeconds(5), endingSession.Questions[0].ClosedAtUtc);
        Assert.False(endingSession.IsQuestionOpen(Now.AddSeconds(5)));
        Assert.Equal(Now.AddSeconds(5), endingSession.EndedAtUtc);
    }

    [Fact]
    public void Scoring_IsOnePointPerCorrectWithoutSpeedBonus()
    {
        var session = StartTwoQuestions(20, 30);
        var first = session.Questions[0];
        var second = session.Questions[1];
        session.OpenNext(Now.AddSeconds(25));

        var correctLate = QuizLiveAnswer.Create(first, Guid.CreateVersion7(), 1, Now.AddSeconds(19));
        var correctEarly = QuizLiveAnswer.Create(second, Guid.CreateVersion7(), 0, Now.AddSeconds(20));
        var wrongAnswer = QuizLiveAnswer.Create(first, Guid.CreateVersion7(), 0, Now.AddSeconds(1));

        Assert.True(correctLate.IsCorrect);
        Assert.True(correctEarly.IsCorrect);
        Assert.False(wrongAnswer.IsCorrect);
        Assert.Equal(2, session.CorrectCount([correctLate, correctEarly, wrongAnswer]));
        Assert.Equal(0, session.CorrectCount([]));

        Assert.Throws<ArgumentNullException>(() => QuizLiveAnswer.Create(null!, Guid.CreateVersion7(), 0, Now));
        Assert.Throws<ArgumentException>(() => QuizLiveAnswer.Create(first, Guid.Empty, 0, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizLiveAnswer.Create(first, Guid.CreateVersion7(), 3, Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => QuizLiveAnswer.Create(first, Guid.CreateVersion7(), -1, Now));
    }
}
