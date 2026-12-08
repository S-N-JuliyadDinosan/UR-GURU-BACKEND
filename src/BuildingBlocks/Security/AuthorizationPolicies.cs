namespace URGuru.BuildingBlocks.Security;

public static class AuthorizationPolicies
{
    public const string StudentOnly = "StudentOnly";
    public const string TeacherOnly = "TeacherOnly";
    public const string AdminOnly = "AdminOnly";
    public const string ApprovedTeacher = "ApprovedTeacher";
    public const string ActiveUser = "ActiveUser";
    public const string AdminOrHr = "AdminOrHr";
}
