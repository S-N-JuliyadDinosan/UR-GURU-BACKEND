using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace URGuru.Api.Persistence;

/// <summary>
/// Oracle's MySQL provider takes the migrations lock with GET_LOCK(name, -1). MySQL treats -1 as "wait forever",
/// but MariaDB 10.4 (the server bundled with XAMPP) returns NULL, and it returns lock results as INT where the
/// provider expects BIGINT. Rewrites the lock statements to a long finite timeout with a BIGINT result.
/// </summary>
public sealed class MariaDbMigrationLockInterceptor : DbCommandInterceptor
{
    public static readonly MariaDbMigrationLockInterceptor Instance = new();

    private static readonly (string From, string To)[] Rewrites =
    [
        // "+ 0 * <bigint literal>" widens the result to BIGINT; MariaDB keeps CAST(... AS SIGNED) of a 1-digit value as INT.
        ("GET_LOCK('__EFMigrationsLock',-1)", "GET_LOCK('__EFMigrationsLock',3600) + 0 * 9223372036854775807"),
        ("RELEASE_LOCK('__EFMigrationsLock')", "RELEASE_LOCK('__EFMigrationsLock') + 0 * 9223372036854775807"),
    ];

    private static void Rewrite(DbCommand command)
    {
        if (!command.CommandText.Contains("__EFMigrationsLock", StringComparison.Ordinal)) return;
        foreach (var (from, to) in Rewrites)
            command.CommandText = command.CommandText.Replace(from, to, StringComparison.Ordinal);
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<object> result)
    {
        Rewrite(command);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Rewrite(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Rewrite(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Rewrite(command);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Rewrite(command);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Rewrite(command);
        return ValueTask.FromResult(result);
    }
}
