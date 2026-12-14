namespace KurumsalSignage.Domain.Identity;

[Flags]
public enum Permission
{
    None = 0,
    ViewContent = 1,
    AnswerQuestions = 2,
    ManageContent = 4,
    ManageTraining = 8,
    ManageQuiz = 16,
    ManageSafetyCounter = 32,
    ManageUsers = 64
}
