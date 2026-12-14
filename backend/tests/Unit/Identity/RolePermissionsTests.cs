using KurumsalSignage.Domain.Identity;

namespace KurumsalSignage.UnitTests.Identity;

public sealed class RolePermissionsTests
{
    [Fact]
    public void Matrix_MatchesSpec()
    {
        // Admin: everything, including user management.
        Assert.True(RolePermissions.Has(UserRole.Admin, Permission.ManageUsers));
        Assert.True(RolePermissions.Has(UserRole.Admin, Permission.ManageContent));
        Assert.True(RolePermissions.Has(UserRole.Admin, Permission.AnswerQuestions));
        Assert.True(RolePermissions.Has(UserRole.Admin, Permission.ViewContent));

        // Safety specialist: content/training/quiz/counter, never user management.
        Assert.False(RolePermissions.Has(UserRole.SafetySpecialist, Permission.ManageUsers));
        Assert.True(RolePermissions.Has(UserRole.SafetySpecialist, Permission.ManageContent));
        Assert.True(RolePermissions.Has(UserRole.SafetySpecialist, Permission.ManageTraining));
        Assert.True(RolePermissions.Has(UserRole.SafetySpecialist, Permission.ManageQuiz));
        Assert.True(RolePermissions.Has(UserRole.SafetySpecialist, Permission.ManageSafetyCounter));

        // Viewer: read-only, no mutation and no answers.
        Assert.True(RolePermissions.Has(UserRole.Viewer, Permission.ViewContent));
        Assert.False(RolePermissions.Has(UserRole.Viewer, Permission.AnswerQuestions));
        Assert.False(RolePermissions.Has(UserRole.Viewer, Permission.ManageContent));
        Assert.False(RolePermissions.Has(UserRole.Viewer, Permission.ManageUsers));

        // Participant: watches training and answers questions only.
        Assert.True(RolePermissions.Has(UserRole.Participant, Permission.ViewContent));
        Assert.True(RolePermissions.Has(UserRole.Participant, Permission.AnswerQuestions));
        Assert.False(RolePermissions.Has(UserRole.Participant, Permission.ManageContent));
        Assert.False(RolePermissions.Has(UserRole.Participant, Permission.ManageUsers));
    }
}
