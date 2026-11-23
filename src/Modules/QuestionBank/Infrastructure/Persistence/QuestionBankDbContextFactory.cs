using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace URGuru.Modules.QuestionBank.Infrastructure.Persistence;

public sealed class QuestionBankDbContextFactory : IDesignTimeDbContextFactory<QuestionBankDbContext>
{
    public QuestionBankDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__SqlServer")
            ?? "Server=(local)\\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True;";
        var options = new DbContextOptionsBuilder<QuestionBankDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "questionbank"))
            .Options;
        return new QuestionBankDbContext(options);
    }
}
