using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.AuditReporting.Domain;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Safeguarding.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class AuditDemoSeeder(URGuruDbContext db)
{
    public async Task SeedAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var primaryAdminId = ctx.Admins.FirstOrDefault()?.Id;

        await SeedAuditLogsAsync(ctx, primaryAdminId, now, ct);
        await SeedSupportCasesAsync(ctx, primaryAdminId, now, ct);
        await SeedCommunityForumAsync(ctx, primaryAdminId, now, ct);
        await SaveOrUpdateManifestAsync(ctx, primaryAdminId, now, ct);
    }

    private async Task SeedAuditLogsAsync(
        DemoSeedContext ctx,
        Guid? adminId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var targetCount = Math.Clamp(ctx.Options.AuditCount, 10, 200);
        var entries = new List<AuditLog>();

        foreach (var t in ctx.Teachers)
        {
            entries.Add(new AuditLog
            {
                Id = DemoSeedConstants.GuidFor($"audit:teacher:{t.Profile.Id:N}"),
                ActorUserId = adminId,
                ActionType = $"TeacherVerification:{t.Profile.VerificationStatus}",
                EntityType = "TeacherProfile",
                EntityId = t.Profile.Id.ToString(),
                Description = $"Teacher onboarding application stage '{t.Profile.ApplicationStage}' for {t.User.FullName}.",
                CreatedAtUtc = t.Profile.VerifiedAtUtc ?? t.Profile.CreatedAtUtc.AddDays(1)
            });
        }

        foreach (var o in ctx.Offerings.Take(10))
        {
            entries.Add(new AuditLog
            {
                Id = DemoSeedConstants.GuidFor($"audit:class:{o.Id:N}"),
                ActorUserId = adminId,
                ActionType = $"Class:{o.Status}",
                EntityType = "ClassOffering",
                EntityId = o.Id.ToString(),
                Description = $"Class '{o.Title}' ({o.Medium}, Grade {o.Grade}) recorded in state {o.Status}.",
                CreatedAtUtc = o.CreatedAtUtc
            });
        }

        foreach (var r in ctx.Refunds)
        {
            entries.Add(new AuditLog
            {
                Id = DemoSeedConstants.GuidFor($"audit:refund:{r.Id:N}"),
                ActorUserId = adminId,
                ActionType = $"Refund:{r.Status}",
                EntityType = "Refund",
                EntityId = r.Id.ToString(),
                Description = $"Refund {r.Id} ({r.Amount:0.00} LKR) marked {r.Status}.",
                CreatedAtUtc = r.CompletedAtUtc ?? r.ReviewedAtUtc ?? r.CreatedAtUtc
            });
        }

        foreach (var a in ctx.XactAttempts.Take(15))
        {
            entries.Add(new AuditLog
            {
                Id = DemoSeedConstants.GuidFor($"audit:xact:{a.Id:N}"),
                ActorUserId = null,
                ActionType = $"XactAttempt:{a.Status}",
                EntityType = "XactAttempt",
                EntityId = a.Id.ToString(),
                Description = $"XACT attempt {a.Status} recorded (Score={a.Score ?? 0m}/{a.MaxScore}).",
                CreatedAtUtc = a.SubmittedAtUtc ?? a.StartedAtUtc
            });
        }

        var idx = 0;
        while (entries.Count < targetCount)
        {
            idx++;
            var p = ctx.Payments.ElementAtOrDefault(idx - 1);
            entries.Add(new AuditLog
            {
                Id = DemoSeedConstants.GuidFor($"audit:general:{idx:D3}"),
                ActorUserId = adminId,
                ActionType = p is not null ? $"Payment:{p.Status}" : "Admin:DirectoryAudit",
                EntityType = p is not null ? "Payment" : "System",
                EntityId = p?.Id.ToString() ?? $"demo-check-{idx:D3}",
                Description = p is not null
                    ? $"PayHere payment {p.ProviderTransactionId} verified in state {p.Status} ({p.Amount:0.00} LKR)."
                    : "Routine admin compliance & content audit check completed.",
                CreatedAtUtc = now.AddHours(-idx * 2)
            });
        }

        foreach (var log in entries.Take(targetCount))
        {
            if (await db.AuditLogs.AnyAsync(a => a.Id == log.Id, ct))
            {
                ctx.Track("AuditLogs", log.Id, false);
                continue;
            }

            db.AuditLogs.Add(log);
            ctx.Track("AuditLogs", log.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task SeedSupportCasesAsync(
        DemoSeedContext ctx,
        Guid? adminId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (ctx.Students.Count == 0) return;

        var caseSpecs = new[]
        {
            (SupportCaseType.HelpRequest, SupportCasePriority.Medium, SupportCaseStatus.Resolved,
                "Unable to download Unit 2 Biology PDF on mobile browser",
                "Resolved: explained time-limited download token refresh."),
            (SupportCaseType.Complaint, SupportCasePriority.High, SupportCaseStatus.UnderReview,
                "Live session audio lag reported in Evening Mechanics batch",
                "Operations team reviewing LiveKit network telemetry log."),
            (SupportCaseType.Safeguarding, SupportCasePriority.Critical, SupportCaseStatus.Open,
                "Suspicious external Telegram group invite shared in comment",
                "Flagged for immediate safeguarding admin review."),
            (SupportCaseType.HelpRequest, SupportCasePriority.Low, SupportCaseStatus.Closed,
                "Question on switching stream from Maths to Bio before enrollment",
                "Guided student via academic profile onboarding screen.")
        };

        for (var i = 0; i < caseSpecs.Length; i++)
        {
            var spec = caseSpecs[i];
            var reporterUserId = ctx.Students[i % ctx.Students.Count].User.Id;
            var caseId = DemoSeedConstants.GuidFor($"support-case:{i + 1}");

            if (await db.SupportCases.AnyAsync(c => c.Id == caseId, ct))
            {
                ctx.Track("SupportCases", caseId, false);
                continue;
            }

            var createdAt = now.AddDays(-(10 - i));
            var sc = new SupportCase
            {
                Id = caseId,
                ReporterUserId = reporterUserId,
                CaseType = spec.Item1,
                Priority = spec.Item2,
                Status = spec.Item3,
                Subject = spec.Item4,
                Description = $"{spec.Item4} (Demo support ticket for Safeguarding/Admin triage).",
                AssignedAdminId = spec.Item3 != SupportCaseStatus.Open ? adminId : null,
                CreatedAtUtc = createdAt,
                UpdatedAtUtc = createdAt.AddHours(3),
                ResolvedAtUtc = spec.Item3 is SupportCaseStatus.Resolved or SupportCaseStatus.Closed
                    ? createdAt.AddHours(6)
                    : null
            };
            db.SupportCases.Add(sc);
            ctx.Track("SupportCases", sc.Id, true);

            if (adminId.HasValue && spec.Item3 != SupportCaseStatus.Open)
            {
                var action = new SupportCaseAction
                {
                    Id = DemoSeedConstants.GuidFor($"support-action:{caseId:N}"),
                    SupportCaseId = caseId,
                    ActorUserId = adminId.Value,
                    ActionType = "StatusUpdated",
                    Notes = spec.Item5,
                    CreatedAtUtc = createdAt.AddHours(4)
                };
                db.SupportCaseActions.Add(action);
                ctx.Track("SupportCaseActions", action.Id, true);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task SeedCommunityForumAsync(
        DemoSeedContext ctx,
        Guid? adminId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        if (ctx.Students.Count < 3 || ctx.Teachers.Count == 0) return;

        var postSpecs = new[]
        {
            (DemoSeedConstants.BioSubjectId, "How to distinguish competitive vs non-competitive inhibition graphs?",
                "Can someone explain how to quickly read Lineweaver-Burk intercepts for GCE A/L Biology Unit 2 MCQs?"),
            (DemoSeedConstants.ChemSubjectId, "Tips for memorizing d-block transition metal ion colors",
                "Looking for concise mnemonics covering Cr2O7^2-, MnO4-, Cu2+, and Fe3+ aqueous observations."),
            (DemoSeedConstants.PhysSubjectId, "Sign convention tips for Kirchoff's loop rule questions",
                "Always getting tripped up when multiple EMFs oppose in Paper II structured questions."),
            (DemoSeedConstants.CmathSubjectId, "Best approach for integrating trigonometric powers sin^3(x)?",
                "Should we convert to sin(x)(1 - cos^2 x) first or use triple-angle identity?")
        };

        for (var i = 0; i < postSpecs.Length; i++)
        {
            var (subjectId, title, content) = postSpecs[i];
            if (!ctx.SubjectsById.ContainsKey(subjectId)) continue;

            var studentAuthor = ctx.Students[i % ctx.Students.Count].User.Id;
            var teacherAuthor = ctx.Teachers[i % Math.Min(4, ctx.Teachers.Count)].User.Id;
            var postId = DemoSeedConstants.GuidFor($"forum-post:{i + 1}");

            if (await db.ForumPosts.AnyAsync(p => p.Id == postId, ct))
            {
                ctx.Track("ForumPosts", postId, false);
                continue;
            }

            var created = now.AddDays(-(7 - i));
            var post = new ForumPost
            {
                Id = postId,
                SubjectId = subjectId,
                AuthorUserId = studentAuthor,
                Title = title,
                Content = content,
                Status = ForumStatus.Active,
                CreatedAtUtc = created
            };
            db.ForumPosts.Add(post);
            ctx.Track("ForumPosts", post.Id, true);

            var commentId = DemoSeedConstants.GuidFor($"forum-comment:{postId:N}:1");
            db.ForumComments.Add(new ForumComment
            {
                Id = commentId,
                ForumPostId = postId,
                AuthorUserId = teacherAuthor,
                Content = "Great question! Break down the fundamental equation first and check the boundary conditions we covered in this week's live session.",
                Status = ForumStatus.Active,
                CreatedAtUtc = created.AddHours(2)
            });
            ctx.Track("ForumComments", commentId, true);

            if (i == postSpecs.Length - 1)
            {
                var reportId = DemoSeedConstants.GuidFor($"forum-report:{postId:N}");
                var reporterId = ctx.Students[(i + 1) % ctx.Students.Count].User.Id;
                db.ForumReports.Add(new ForumReport
                {
                    Id = reportId,
                    ForumPostId = postId,
                    ReportedByUserId = reporterId,
                    Reason = "Demo moderation queue sample report (checked harmless).",
                    Status = ForumReportStatus.Dismissed,
                    ReviewedByAdminId = adminId,
                    ReviewedAtUtc = created.AddHours(5),
                    CreatedAtUtc = created.AddHours(4)
                });
                ctx.Track("ForumReports", reportId, true);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task SaveOrUpdateManifestAsync(
        DemoSeedContext ctx,
        Guid? adminId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        ctx.Manifest.LastSeededAtUtc = DateTimeOffset.UtcNow;

        var existingManifest = await db.AuditLogs
            .OrderByDescending(a => a.CreatedAtUtc)
            .FirstOrDefaultAsync(a =>
                a.EntityType == DemoSeedConstants.ManifestEntityType &&
                a.EntityId == DemoSeedConstants.ManifestEntityId, ct);

        var serialized = JsonSerializer.Serialize(ctx.Manifest);
        if (existingManifest is null)
        {
            db.AuditLogs.Add(new AuditLog
            {
                Id = DemoSeedConstants.GuidFor("audit:demo-manifest-v1"),
                ActorUserId = adminId,
                ActionType = "DemoSeeder:Completed",
                EntityType = DemoSeedConstants.ManifestEntityType,
                EntityId = DemoSeedConstants.ManifestEntityId,
                Description = $"Demo seeder manifest tracking {ctx.Manifest.IdsByEntity.Sum(kv => kv.Value.Count)} demo-owned entity IDs.",
                AfterData = serialized,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
        }
        else
        {
            // Merge previously tracked IDs + newly tracked IDs cleanly so repeated partial runs preserve ownership
            if (!string.IsNullOrWhiteSpace(existingManifest.AfterData))
            {
                try
                {
                    var prev = JsonSerializer.Deserialize<DemoManifestPayload>(existingManifest.AfterData);
                    if (prev is not null)
                    {
                        foreach (var (key, ids) in prev.IdsByEntity)
                        {
                            if (!ctx.Manifest.IdsByEntity.TryGetValue(key, out var currentIds))
                            {
                                currentIds = [];
                                ctx.Manifest.IdsByEntity[key] = currentIds;
                            }

                            foreach (var id in ids.Where(id => !currentIds.Contains(id)))
                            {
                                currentIds.Add(id);
                            }
                        }

                        foreach (var sk in prev.StorageKeys.Where(sk => !ctx.Manifest.StorageKeys.Contains(sk)))
                        {
                            ctx.Manifest.StorageKeys.Add(sk);
                        }
                    }
                }
                catch
                {
                    // Replace corrupt manifest payload with current clean manifest
                }
            }

            existingManifest.AfterData = JsonSerializer.Serialize(ctx.Manifest);
            existingManifest.Description = $"Demo seeder manifest tracking {ctx.Manifest.IdsByEntity.Sum(kv => kv.Value.Count)} demo-owned entity IDs.";
            existingManifest.CreatedAtUtc = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }
}
