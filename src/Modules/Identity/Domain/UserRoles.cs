namespace URGuru.Modules.Identity.Domain;

public static class UserRoles
{
    public const string Student = "Student";
    public const string Teacher = "Teacher";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Student, Teacher, Admin];
}
