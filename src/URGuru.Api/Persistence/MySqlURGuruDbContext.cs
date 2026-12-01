using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace URGuru.Api.Persistence;

/// <summary>
/// The same model as <see cref="URGuruDbContext"/>, adapted for MySQL / MariaDB (e.g. the XAMPP server), used when
/// Database:Provider=MySql. It is a separate type only so it can keep its own migrations (Persistence/MySqlMigrations)
/// next to the SQL Server ones. Services still resolve it as <see cref="URGuruDbContext"/>.
/// </summary>
public sealed class MySqlURGuruDbContext(DbContextOptions<MySqlURGuruDbContext> options) : URGuruDbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        // MySQL has no offset-aware type: store every timestamp as UTC with microsecond precision.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>().HaveColumnType("datetime(6)");
        configurationBuilder.Properties<DateTime>().HaveColumnType("datetime(6)");
        // MySql.Data reads DATE as DateTime and TIME as TimeSpan; it cannot materialize DateOnly / TimeOnly directly.
        configurationBuilder.Properties<DateOnly>().HaveConversion<DateOnlyConverter>().HaveColumnType("date");
        configurationBuilder.Properties<TimeOnly>().HaveConversion<TimeOnlyConverter>().HaveColumnType("time(6)");
    }

    private sealed class DateOnlyConverter() : ValueConverter<DateOnly, DateTime>(
        value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));

    private sealed class TimeOnlyConverter() : ValueConverter<TimeOnly, TimeSpan>(
        value => value.ToTimeSpan(), value => TimeOnly.FromTimeSpan(value));

    private sealed class UtcDateTimeOffsetConverter() : ValueConverter<DateTimeOffset, DateTime>(
        value => value.UtcDateTime,
        value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        foreach (var entity in builder.Model.GetEntityTypes())
        {
            // MySQL has no schemas inside a database: "identity"."Users" becomes the table identity_Users.
            if (entity.GetSchema() is { Length: > 0 } schema && entity.GetTableName() is { } table)
            {
                entity.SetSchema(null);
                entity.SetTableName($"{schema}_{table}");
            }

            // Check constraints are written with SQL Server [brackets]; MySQL quotes identifiers with backticks.
            foreach (var check in entity.GetCheckConstraints().ToList())
            {
                var (modelName, sql) = (check.ModelName, check.Sql.Replace('[', '`').Replace(']', '`'));
                entity.RemoveCheckConstraint(modelName);
                entity.AddCheckConstraint(modelName, sql);
            }

            foreach (var property in entity.GetProperties())
            {
                if (string.Equals(property.GetColumnType(), "nvarchar(max)", StringComparison.OrdinalIgnoreCase))
                    property.SetColumnType("longtext");

                // SQL Server rowversion has no MySQL equivalent: keep it as a concurrency token the app refreshes on save.
                if (IsAppManagedRowVersion(property))
                {
                    property.ValueGenerated = ValueGenerated.Never;
                    property.SetColumnType("varbinary(16)");
                }
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        RefreshRowVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RefreshRowVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private static bool IsAppManagedRowVersion(IReadOnlyProperty property) =>
        property.ClrType == typeof(byte[]) && property.IsConcurrencyToken;

    /// <summary>New token per insert/update; the original value still guards the UPDATE's WHERE clause.</summary>
    private void RefreshRowVersions()
    {
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (PropertyEntry property in entry.Properties)
                if (IsAppManagedRowVersion(property.Metadata))
                    property.CurrentValue = Guid.NewGuid().ToByteArray();
        }
    }
}

/// <summary>Lets `dotnet ef migrations add ... --context MySqlURGuruDbContext` build the model without starting the API.</summary>
public sealed class MySqlURGuruDbContextFactory : IDesignTimeDbContextFactory<MySqlURGuruDbContext>
{
    public MySqlURGuruDbContext CreateDbContext(string[] args) => new(new DbContextOptionsBuilder<MySqlURGuruDbContext>()
        .UseURGuruMySql(Environment.GetEnvironmentVariable("ConnectionStrings__MySql")
                        ?? "Server=localhost;Port=3306;Database=urguru;User=root;Password=;")
        .Options);
}

public static class MySqlDbContextOptionsExtensions
{
    /// <summary>
    /// Creates the database as utf8mb4 if it is missing. XAMPP's server default is latin1, which would corrupt
    /// Tamil / Sinhala text; tables inherit the database character set.
    /// </summary>
    public static async Task EnsureUtf8DatabaseAsync(string connectionString)
    {
        var builder = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(connectionString);
        var database = builder.Database;
        if (string.IsNullOrWhiteSpace(database) || database.Contains('`'))
            throw new InvalidOperationException("ConnectionStrings:MySql must name a database (Database=...).");
        builder.Database = "";
        await using var connection = new MySql.Data.MySqlClient.MySqlConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE IF NOT EXISTS `{database}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci";
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>MySQL / MariaDB provider plus the MariaDB-compatible migrations lock.</summary>
    public static DbContextOptionsBuilder UseURGuruMySql(this DbContextOptionsBuilder options, string connectionString) =>
        options.UseMySQL(connectionString).AddInterceptors(MariaDbMigrationLockInterceptor.Instance);

    public static DbContextOptionsBuilder<T> UseURGuruMySql<T>(this DbContextOptionsBuilder<T> options, string connectionString)
        where T : DbContext => (DbContextOptionsBuilder<T>)UseURGuruMySql((DbContextOptionsBuilder)options, connectionString);
}
