using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Modules.Catalog.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class AdminDemoSeeder(
    URGuruDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager)
{
    private static readonly (Guid SubjectId, string VersionName, int Year, string[] TopicNames)[] SyllabusCatalog =
    [
        (DemoSeedConstants.BioSubjectId, "2024 GCE A/L Biology Syllabus", 2024,
        [
            "Introduction to Biology & Chemical Basis of Life",
            "Cell Structure, Enzymes & Cellular Respiration",
            "Evolution, Diversity & Plant Form and Function",
            "Animal Physiology: Nutrition, Transport & Immunity",
            "Molecular Genetics, Biotechnology & Ecology"
        ]),
        (DemoSeedConstants.ChemSubjectId, "2024 GCE A/L Chemistry Syllabus", 2024,
        [
            "Atomic Structure, Bonding & Chemical Calculations",
            "Chemical Energetics & Thermodynamics",
            "Reaction Kinetics & Chemical Equilibrium",
            "s, p, d Block Inorganic Chemistry",
            "Hydrocarbons, Alcohols & Organic Synthesis"
        ]),
        (DemoSeedConstants.PhysSubjectId, "2024 GCE A/L Physics Syllabus", 2024,
        [
            "Measurement, Vectors & Linear Mechanics",
            "Rotational Dynamics, Oscillations & Waves",
            "Optics, Thermal Physics & Kinetic Theory",
            "Electrostatics, Current Electricity & Electromagnetism",
            "Electronics, Nuclear Physics & Radiation"
        ]),
        (DemoSeedConstants.CmathSubjectId, "2024 GCE A/L Combined Mathematics Syllabus", 2024,
        [
            "Real Numbers, Polynomials & Algebraic Functions",
            "Differential & Integral Calculus",
            "Vectors, Matrices & Coordinate Geometry",
            "Statics, Dynamics & Projectile Motion",
            "Probability, Permutations & Differential Equations"
        ])
    ];

    public async Task<string?> ValidateMasterCatalogueAsync(DemoSeedContext ctx)
    {
        var ct = ctx.CancellationToken;

        foreach (var roleName in new[] { UserRoles.Admin, UserRoles.Teacher, UserRoles.Student })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                return $"Missing required identity role '{roleName}'. Apply database migrations before running demo seeder.";
            }
        }

        var streams = await db.Streams
            .Where(s => s.Id == DemoSeedConstants.BioStreamId || s.Id == DemoSeedConstants.MathsStreamId)
            .ToListAsync(ct);

        if (streams.All(s => s.Id != DemoSeedConstants.BioStreamId) ||
            streams.All(s => s.Id != DemoSeedConstants.MathsStreamId))
        {
            return "Missing required A/L streams (BIO / MATHS). Master catalogue migrations must be applied first; demo seeder will not create duplicate streams.";
        }

        var requiredSubjectIds = new[]
        {
            DemoSeedConstants.BioSubjectId,
            DemoSeedConstants.ChemSubjectId,
            DemoSeedConstants.PhysSubjectId,
            DemoSeedConstants.CmathSubjectId
        };

        var subjects = await db.Subjects
            .Where(s => requiredSubjectIds.Contains(s.Id))
            .ToListAsync(ct);

        if (subjects.Count < requiredSubjectIds.Length)
        {
            var missing = requiredSubjectIds.Except(subjects.Select(s => s.Id));
            return $"Missing required A/L catalogue subject ID(s): {string.Join(", ", missing)}. Demo seeder will not fabricate duplicate subjects.";
        }

        foreach (var subject in subjects)
        {
            ctx.SubjectsById[subject.Id] = subject;
        }

        return null;
    }

    public async Task SeedAsync(DemoSeedContext ctx, bool resetPasswords = false)
    {
        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;

        var adminSpecs = new (string Email, string FullName)[]
        {
            (DemoSeedConstants.AdminDemoEmail, "Kavitha Subramaniam"),
            (DemoSeedConstants.AdminOpsEmail, "Nalin Jayawardena")
        };

        var count = Math.Clamp(ctx.Options.AdminCount, 1, adminSpecs.Length);
        for (var i = 0; i < count; i++)
        {
            var (email, fullName) = adminSpecs[i];
            var (user, created) = await EnsureAdminUserAsync(
                email,
                fullName,
                ctx.Options.AdminDemoPassword,
                now,
                resetPasswords);
            ctx.Admins.Add(user);
            ctx.Track("Admins", user.Id, created);
        }

        var primaryAdmin = ctx.Admins[0];

        // Initialize AdminBootstrapState only if no bootstrap record exists yet
        var bootstrapState = await db.AdminBootstrapStates.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (bootstrapState is null)
        {
            db.AdminBootstrapStates.Add(new AdminBootstrapState
            {
                Id = 1,
                IsCompleted = true,
                CompletedAtUtc = now,
                InitialAdminUserId = primaryAdmin.Id,
                CompletionSource = "DemoSeeder"
            });
            await db.SaveChangesAsync(ct);
        }

        await EnsureSyllabusesAndTopicsAsync(ctx, ct);
        await EnsureSingleActivePricingPolicyAsync(ctx, primaryAdmin.Id, now, ct);
    }

    private async Task<(ApplicationUser User, bool Created)> EnsureAdminUserAsync(
        string email,
        string fullName,
        string password,
        DateTimeOffset now,
        bool resetPassword)
    {
        var user = await userManager.FindByEmailAsync(email);
        var created = false;

        if (user is null)
        {
            var id = DemoSeedConstants.GuidFor($"user:admin:{email}");
            if (await db.Users.AnyAsync(u => u.Id == id))
            {
                id = Guid.NewGuid();
            }

            user = new ApplicationUser
            {
                Id = id,
                UserName = email,
                Email = email,
                FullName = fullName,
                EmailConfirmed = true,
                PhoneNumberConfirmed = true,
                IsActive = true,
                CreatedAtUtc = now.AddDays(-90)
            };

            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Failed to create demo admin '{email}': {string.Join("; ", createResult.Errors.Select(e => e.Description))}");
            }

            created = true;
        }
        else
        {
            var dirty = false;
            if (!user.EmailConfirmed) { user.EmailConfirmed = true; dirty = true; }
            if (!user.IsActive) { user.IsActive = true; dirty = true; }
            if (user.SuspendedAtUtc is not null) { user.SuspendedAtUtc = null; user.SuspensionReason = null; dirty = true; }
            if (string.IsNullOrWhiteSpace(user.FullName)) { user.FullName = fullName; dirty = true; }
            if (dirty)
            {
                await userManager.UpdateAsync(user);
            }

            if (resetPassword)
            {
                if (await userManager.HasPasswordAsync(user))
                {
                    await userManager.RemovePasswordAsync(user);
                }

                await userManager.AddPasswordAsync(user, password);
            }
        }

        if (!await userManager.IsInRoleAsync(user, UserRoles.Admin))
        {
            await userManager.AddToRoleAsync(user, UserRoles.Admin);
        }

        return (user, created);
    }

    private async Task EnsureSyllabusesAndTopicsAsync(DemoSeedContext ctx, CancellationToken ct)
    {
        foreach (var (subjectId, versionName, year, topicNames) in SyllabusCatalog)
        {
            var existingCurrent = await db.SyllabusVersions
                .FirstOrDefaultAsync(v => v.SubjectId == subjectId && v.IsCurrent, ct);

            if (existingCurrent is null)
            {
                var svId = DemoSeedConstants.GuidFor($"syllabus:{subjectId:N}:{year}");
                existingCurrent = new SyllabusVersion
                {
                    Id = svId,
                    SubjectId = subjectId,
                    VersionName = versionName,
                    EffectiveYear = year,
                    IsCurrent = true
                };
                db.SyllabusVersions.Add(existingCurrent);
                ctx.Track("SyllabusVersions", existingCurrent.Id, true);
            }
            else
            {
                ctx.Track("SyllabusVersions", existingCurrent.Id, false);
            }

            ctx.CurrentSyllabusesBySubject[subjectId] = existingCurrent;

            var hasTopics = await db.Topics.AnyAsync(t => t.SyllabusVersionId == existingCurrent.Id, ct);
            if (!hasTopics)
            {
                for (var idx = 0; idx < topicNames.Length; idx++)
                {
                    var topic = new Topic
                    {
                        Id = DemoSeedConstants.GuidFor($"topic:{existingCurrent.Id:N}:{idx + 1}"),
                        SyllabusVersionId = existingCurrent.Id,
                        UnitNumber = idx + 1,
                        Name = topicNames[idx],
                        OrderIndex = idx + 1
                    };
                    db.Topics.Add(topic);
                    ctx.Track("Topics", topic.Id, true);
                }
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureSingleActivePricingPolicyAsync(
        DemoSeedContext ctx,
        Guid adminUserId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var activePolicies = await db.PricingPolicies
            .Where(p => p.IsActive)
            .OrderByDescending(p => p.EffectiveFromUtc)
            .ToListAsync(ct);

        if (activePolicies.Count == 1)
        {
            ctx.ActivePricingPolicy = activePolicies[0];
            return;
        }

        if (activePolicies.Count > 1)
        {
            ctx.ActivePricingPolicy = activePolicies[0];
            ctx.Warnings.Add($"Detected {activePolicies.Count} active PricingPolicies; reused newest policy ({activePolicies[0].Id}) without modifying existing non-demo policy rows.");
            return;
        }

        var policy = new PricingPolicy
        {
            Id = DemoSeedConstants.GuidFor("pricing-policy:demo-2026"),
            HourlyRate = 1250.00m,
            CommissionPercentage = 15.00m,
            MaximumBatchCapacity = 20,
            EffectiveFromUtc = now.AddDays(-120),
            IsActive = true,
            CreatedByAdminId = adminUserId,
            CreatedAtUtc = now.AddDays(-120)
        };

        db.PricingPolicies.Add(policy);
        await db.SaveChangesAsync(ct);
        ctx.ActivePricingPolicy = policy;
        ctx.Track("PricingPolicies", policy.Id, true);
    }
}
