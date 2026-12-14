namespace KurumsalSignage.Domain.Identity;

public static class RolePermissions
{
    public static bool Has(UserRole role, Permission permission) => role switch
    {
        UserRole.Admin => true,
        UserRole.SafetySpecialist => permission is
            Permission.ViewContent
            or Permission.AnswerQuestions
            or Permission.ManageContent
            or Permission.ManageTraining
            or Permission.ManageQuiz
            or Permission.ManageSafetyCounter,
        UserRole.Viewer => permission == Permission.ViewContent,
        UserRole.Participant => permission is Permission.ViewContent or Permission.AnswerQuestions,
        _ => false
    };
}
