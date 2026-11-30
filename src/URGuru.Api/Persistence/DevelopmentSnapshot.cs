using System.Collections;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace URGuru.Api.Persistence;

/// <summary>
/// Development-only persistence for the in-memory database (Database:UseInMemory=true): every committed change is
/// written to a JSON file (debounced) and the file is loaded back on start, so test data survives API restarts
/// without installing SQL Server. Not used in any other environment. Delete the file to start from fresh seed data.
/// </summary>
public sealed class DevelopmentSnapshot(IServiceProvider services, ILogger<DevelopmentSnapshot> logger, string path)
    : IDisposable
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Timer? _timer;
    private volatile bool _loading;

    public string FilePath => path;

    /// <summary>Called after every successful SaveChanges; writes the snapshot shortly after activity settles.</summary>
    public void ScheduleSave()
    {
        if (_loading) return;
        _timer ??= new Timer(_ => _ = SaveAsync(), null, Timeout.Infinite, Timeout.Infinite);
        _timer.Change(750, Timeout.Infinite);
    }

    private static IEnumerable<IEntityType> Tables(DbContext db) => db.Model.GetEntityTypes()
        .Where(t => !t.IsOwned() && t.ClrType != typeof(Dictionary<string, object>) && t.FindPrimaryKey() is not null);

    private static IEnumerable<IProperty> Columns(IEntityType type) =>
        type.GetProperties().Where(p => p.PropertyInfo is not null);

    public async Task SaveAsync()
    {
        await _gate.WaitAsync();
        try
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var snapshot = new Dictionary<string, List<Dictionary<string, object?>>>();
            foreach (var type in Tables(db))
            {
                var rows = new List<Dictionary<string, object?>>();
                foreach (var entity in (IEnumerable)Set(db, type.ClrType))
                    rows.Add(Columns(type).ToDictionary(p => p.Name, p => p.PropertyInfo!.GetValue(entity)));
                snapshot[type.Name] = rows;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(snapshot, Json));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not write the development database snapshot.");
        }
        finally { _gate.Release(); }
    }

    /// <summary>Loads the snapshot into the (freshly created) in-memory store. Returns false when no file exists.</summary>
    public async Task<bool> LoadAsync()
    {
        if (!File.Exists(path)) return false;
        _loading = true;
        try
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            await db.Database.EnsureCreatedAsync(); // reference seed data (roles, streams, subjects)
            var snapshot = JsonSerializer.Deserialize<Dictionary<string, List<Dictionary<string, JsonElement>>>>(
                await File.ReadAllTextAsync(path), Json) ?? [];
            var loaded = 0;
            foreach (var type in Tables(db))
            {
                if (!snapshot.TryGetValue(type.Name, out var rows)) continue;
                var columns = Columns(type).ToList();
                var key = type.FindPrimaryKey()!.Properties;
                foreach (var row in rows)
                {
                    var entity = Activator.CreateInstance(type.ClrType, nonPublic: true)!;
                    foreach (var column in columns)
                        if (row.TryGetValue(column.Name, out var value))
                            column.PropertyInfo!.SetValue(entity, value.Deserialize(column.ClrType, Json));
                    var keyValues = key.Select(k => k.PropertyInfo!.GetValue(entity)).ToArray();
                    if (await db.FindAsync(type.ClrType, keyValues) is not null) continue; // already seeded
                    db.Add(entity);
                    loaded++;
                }
            }
            await db.SaveChangesAsync();
            logger.LogWarning("Development database restored from {Path} ({Rows} rows).", path, loaded);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not load the development database snapshot {Path}; starting from seed data.", path);
            return false;
        }
        finally { _loading = false; }
    }

    private static object Set(DbContext db, Type clrType) =>
        typeof(EntityFrameworkQueryableExtensions).GetMethod(nameof(EntityFrameworkQueryableExtensions.AsNoTracking))!
            .MakeGenericMethod(clrType).Invoke(null, [
                typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(clrType).Invoke(db, null)])!;

    public void Dispose() => _timer?.Dispose();
}

/// <summary>Schedules a snapshot write after each committed SaveChanges (development in-memory mode only).</summary>
public sealed class DevelopmentSnapshotInterceptor(DevelopmentSnapshot snapshot) : SaveChangesInterceptor
{
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        snapshot.ScheduleSave();
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        snapshot.ScheduleSave();
        return ValueTask.FromResult(result);
    }
}
