using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using URGuru.Modules.AuditReporting.Domain.Entities;
using URGuru.Modules.AuditReporting.Infrastructure.Persistence;
using URGuru.Modules.Identity.Infrastructure.Persistence;
using URGuru.Modules.Profiles.Infrastructure.Persistence;

namespace URGuru.Api.Infrastructure.Auth;

public sealed class AdminAuditCoordinator(IDataProtectionProvider protection)
{
    private readonly IDataProtector _protector = protection.CreateProtector("URGuru.AdminAuditReason.v1");

    public async Task SaveAsync(IdentityDbContext identity, AuditReportingDbContext registeredAudit,
        Guid actorId, string action, string entityType, Guid entityId, string reason,
        CancellationToken cancellationToken)
    {
        var auditId = Guid.NewGuid();
        var item = new AuditEvent { AuditId = auditId, ActorUserId = actorId, Action = action,
            EntityType = entityType, EntityId = entityId, OccurredAt = DateTime.UtcNow,
            RestrictedMetaRef = "auditreason:" + auditId.ToString("N"),
            EventHash = AuthSecurity.Sha256(action + ":" + entityId + ":" + reason),
            OutcomeCode = "Completed", SourceModule = "Identity" };
        var detail = new AuditReason { AuditId = auditId, ProtectedText = _protector.Protect(reason),
            CreatedAt = DateTime.UtcNow };
        if (identity.Database.IsRelational())
        {
            await identity.Database.OpenConnectionAsync(cancellationToken);
            await using var transaction = await identity.Database.BeginTransactionAsync(cancellationToken);
            var options = new DbContextOptionsBuilder<AuditReportingDbContext>()
                .UseSqlServer(identity.Database.GetDbConnection()).Options;
            await using var audit = new AuditReportingDbContext(options);
            await audit.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken);
            audit.AuditEvent.Add(item);
            audit.AuditReason.Add(detail);
            await identity.SaveChangesAsync(cancellationToken);
            await audit.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            registeredAudit.AuditEvent.Add(item);
            registeredAudit.AuditReason.Add(detail);
            await identity.SaveChangesAsync(cancellationToken);
            await registeredAudit.SaveChangesAsync(cancellationToken);
        }
    }

    public string UnprotectReason(string protectedReason) => _protector.Unprotect(protectedReason);

    public async Task<Guid> SaveProfilesAsync(ProfilesDbContext profiles, AuditReportingDbContext registeredAudit,
        Guid actorId, string action, string entityType, Guid entityId, string reason,
        CancellationToken cancellationToken)
    {
        var auditId = Guid.NewGuid();
        var item = new AuditEvent { AuditId = auditId, ActorUserId = actorId, Action = action,
            EntityType = entityType, EntityId = entityId, OccurredAt = DateTime.UtcNow,
            RestrictedMetaRef = "auditreason:" + auditId.ToString("N"),
            EventHash = AuthSecurity.Sha256(action + ":" + entityId + ":" + reason),
            OutcomeCode = "Completed", SourceModule = "Profiles" };
        var detail = new AuditReason { AuditId = auditId, ProtectedText = _protector.Protect(reason),
            CreatedAt = DateTime.UtcNow };
        if (profiles.Database.IsRelational())
        {
            await profiles.Database.OpenConnectionAsync(cancellationToken);
            await using var transaction = await profiles.Database.BeginTransactionAsync(cancellationToken);
            var options = new DbContextOptionsBuilder<AuditReportingDbContext>()
                .UseSqlServer(profiles.Database.GetDbConnection()).Options;
            await using var audit = new AuditReportingDbContext(options);
            await audit.Database.UseTransactionAsync(transaction.GetDbTransaction(), cancellationToken);
            audit.AuditEvent.Add(item);
            audit.AuditReason.Add(detail);
            await profiles.SaveChangesAsync(cancellationToken);
            await audit.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else
        {
            registeredAudit.AuditEvent.Add(item);
            registeredAudit.AuditReason.Add(detail);
            await profiles.SaveChangesAsync(cancellationToken);
            await registeredAudit.SaveChangesAsync(cancellationToken);
        }
        return auditId;
    }
}
