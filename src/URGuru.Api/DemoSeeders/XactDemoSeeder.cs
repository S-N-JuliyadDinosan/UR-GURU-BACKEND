using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Persistence;
using URGuru.Api.Xact;
using URGuru.Modules.Assessment.Domain;
using URGuru.Modules.QuestionBank.Domain;

namespace URGuru.Api.DemoSeeders;

public sealed class XactDemoSeeder(URGuruDbContext db)
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private sealed record QuestionTemplate(
        Guid SubjectId,
        string TopicId,
        string TopicName,
        string Difficulty,
        string Stem,
        string OptA,
        string OptB,
        string OptC,
        string OptD,
        string CorrectOptionId,
        string Explanation);

    private static readonly QuestionTemplate[] AcademicBank =
    [
        // Biology (BIO)
        new(DemoSeedConstants.BioSubjectId, "BIO-U1", "Cell Biology & Bioenergetics", "Easy",
            "Which cellular organelle is the primary site of oxidative phosphorylation and ATP synthesis in eukaryotic cells?",
            "Golgi apparatus", "Mitochondrion", "Smooth endoplasmic reticulum", "Lysosome", "opt-b",
            "The inner mitochondrial membrane houses the electron transport chain and ATP synthase required for oxidative phosphorylation."),
        new(DemoSeedConstants.BioSubjectId, "BIO-U2", "Enzymes & Metabolic Pathways", "Medium",
            "In competitive enzyme inhibition, how does increasing substrate concentration affect Vmax and apparent Km?",
            "Vmax decreases and Km stays constant", "Vmax stays constant and apparent Km increases", "Both Vmax and Km decrease", "Both Vmax and Km remain unchanged", "opt-b",
            "A competitive inhibitor competes with substrate at the active site; high substrate concentration outcompetes it, keeping Vmax unchanged while increasing apparent Km."),
        new(DemoSeedConstants.BioSubjectId, "BIO-U3", "Plant Physiology & Photosynthesis", "Medium",
            "During the Calvin cycle of C3 photosynthesis, which enzyme catalyzes the fixation of CO2 to ribulose-1,5-bisphosphate (RuBP)?",
            "PEP carboxylase", "RuBisCO", "NADP+ reductase", "ATP synthase", "opt-b",
            "Ribulose-1,5-bisphosphate carboxylase-oxygenase (RuBisCO) fixes atmospheric CO2 onto RuBP to form unstable 6-carbon intermediates."),
        new(DemoSeedConstants.BioSubjectId, "BIO-U4", "Human Physiology & Immunity", "Hard",
            "Which chamber of the human heart pumps oxygenated blood directly into the systemic aorta?",
            "Right atrium", "Right ventricle", "Left atrium", "Left ventricle", "opt-d",
            "Oxygenated blood from the lungs enters the left atrium, moves to the left ventricle, and is ejected under high pressure into the aorta."),
        new(DemoSeedConstants.BioSubjectId, "BIO-U5", "Molecular Genetics & Biotechnology", "Hard",
            "Which enzyme synthesizes a complementary DNA strand in the 5' to 3' direction during PCR thermal cycling?",
            "DNA ligase", "Restriction endonuclease", "Taq DNA polymerase", "RNA primase", "opt-c",
            "Thermostable Taq DNA polymerase withstands PCR denaturation temperatures and extends primers in the 5' -> 3' direction."),

        // Chemistry (CHEM)
        new(DemoSeedConstants.ChemSubjectId, "CHEM-U1", "Atomic Structure & Bonding", "Easy",
            "What is the molecular geometry and approximate bond angle of methane (CH4) according to VSEPR theory?",
            "Trigonal planar, 120°", "Tetrahedral, 109.5°", "Linear, 180°", "Bent, 104.5°", "opt-b",
            "Four equivalent bonding electron pairs around central carbon repel symmetrically into a tetrahedral geometry with 109.5° bond angles."),
        new(DemoSeedConstants.ChemSubjectId, "CHEM-U2", "Chemical Energetics & Thermodynamics", "Medium",
            "According to Hess's Law, the total enthalpy change of a chemical reaction depends on which factor?",
            "Only the number of intermediate steps", "Only the catalyst used", "Only the initial reactants and final products state", "Only the activation energy", "opt-c",
            "Enthalpy is a state function, so ΔH depends solely on the initial and final states regardless of the reaction pathway."),
        new(DemoSeedConstants.ChemSubjectId, "CHEM-U3", "Chemical Kinetics & Equilibrium", "Medium",
            "For an exothermic equilibrium reaction, increasing temperature shifts the equilibrium position in which direction?",
            "Forward towards products, increasing Kc", "Reverse towards reactants, decreasing Kc", "No shift occurs", "Equal increase in both forward and reverse rates", "opt-b",
            "By Le Chatelier's principle, heating favors the endothermic reverse direction for an exothermic forward reaction, lowering Kc."),
        new(DemoSeedConstants.ChemSubjectId, "CHEM-U4", "Inorganic s, p, d Block Chemistry", "Hard",
            "Which transition metal ion commonly exhibits a characteristic purple aqueous color due to a d7 or permanganate oxidation state?",
            "Zn2+", "Sc3+", "MnO4-", "Mg2+", "opt-c",
            "The permanganate ion (MnO4-, Mn +7) exhibits intense purple color caused by ligand-to-metal charge transfer."),
        new(DemoSeedConstants.ChemSubjectId, "CHEM-U5", "Organic Reaction Mechanisms", "Hard",
            "Which reagent converts a primary alcohol directly to a carboxylic acid under reflux?",
            "NaBH4 in methanol", "Acidified K2Cr2O7 under reflux", "HBr at room temperature", "H2 with Pd/C", "opt-b",
            "Refluxing a primary alcohol with excess acidified potassium dichromate(VI) oxidizes it sequentially through an aldehyde to a carboxylic acid."),

        // Physics (PHYS)
        new(DemoSeedConstants.PhysSubjectId, "PHYS-U1", "Mechanics & Circular Motion", "Easy",
            "A body moves in a horizontal circle at constant speed v and radius r. What is the direction of its centripetal acceleration?",
            "Tangential in direction of motion", "Radially outward from center", "Radially inward toward the center", "Perpendicular to the plane of orbit", "opt-c",
            "Uniform circular motion constantly changes velocity direction inward toward the circle's center, giving centripetal acceleration v^2/r radially inward."),
        new(DemoSeedConstants.PhysSubjectId, "PHYS-U2", "Oscillations & Waves", "Medium",
            "In simple harmonic motion, where is the magnitude of the restoring acceleration maximum?",
            "At the equilibrium position", "At maximum displacement (amplitude)", "Halfway to amplitude only", "When velocity is maximum", "opt-b",
            "Since a = -ω^2 x, acceleration magnitude peaks when displacement x equals ±A (maximum amplitude)."),
        new(DemoSeedConstants.PhysSubjectId, "PHYS-U3", "Thermal Physics & Gases", "Medium",
            "For an ideal gas undergoing an isothermal expansion, what happens to its internal energy U?",
            "Internal energy increases linearly", "Internal energy drops to zero", "Internal energy remains constant", "Work done equals internal energy drop", "opt-c",
            "Ideal gas internal energy depends exclusively on absolute temperature T; at constant T (isothermal), ΔU = 0."),
        new(DemoSeedConstants.PhysSubjectId, "PHYS-U4", "Electric Fields & Circuits", "Hard",
            "Two identical resistors R are connected in parallel across an ideal battery V. What is the equivalent resistance?",
            "2R", "R", "R / 2", "R / 4", "opt-c",
            "For parallel resistors, 1/Req = 1/R + 1/R = 2/R, yielding Req = R/2."),
        new(DemoSeedConstants.PhysSubjectId, "PHYS-U5", "Electronics & Nuclear Physics", "Hard",
            "A radioactive isotope has a half-life of 6 hours. What fraction of the original undecayed nuclei remains after 18 hours?",
            "1/2", "1/4", "1/8", "1/16", "opt-c",
            "18 hours corresponds to 3 half-lives (18/6 = 3), so (1/2)^3 = 1/8 of the initial nuclei remain."),

        // Combined Mathematics (CMATH)
        new(DemoSeedConstants.CmathSubjectId, "CMATH-U1", "Algebra & Quadratic Equations", "Easy",
            "If the quadratic equation ax^2 + bx + c = 0 has two equal real roots, what is true about the discriminant Δ = b^2 - 4ac?",
            "Δ > 0", "Δ = 0", "Δ < 0", "Δ = 1", "opt-b",
            "Equal (repeated) real roots occur precisely when the discriminant b^2 - 4ac equals zero."),
        new(DemoSeedConstants.CmathSubjectId, "CMATH-U2", "Differential & Integral Calculus", "Medium",
            "What is the derivative of f(x) = ln(3x^2 + 1) with respect to x?",
            "1 / (3x^2 + 1)", "6x / (3x^2 + 1)", "6 / (3x^2 + 1)", "3x^2 / (3x^2 + 1)", "opt-b",
            "Applying the chain rule to ln(u) gives u'/u = 6x / (3x^2 + 1)."),
        new(DemoSeedConstants.CmathSubjectId, "CMATH-U3", "Vectors & Coordinate Geometry", "Medium",
            "Two non-zero vectors a and b are perpendicular if and only if which expression holds?",
            "a · b = 0", "|a × b| = 0", "a + b = 0", "a · b = |a||b|", "opt-a",
            "The dot product a · b = |a||b|cos(θ) vanishes when θ = 90°."),
        new(DemoSeedConstants.CmathSubjectId, "CMATH-U4", "Statics & Dynamics", "Hard",
            "A particle is projected at speed u and angle θ above horizontal ground (neglecting air resistance). What is its horizontal range R?",
            "u^2 sin(θ) / g", "u^2 sin(2θ) / g", "u^2 cos^2(θ) / (2g)", "2u sin(θ) / g", "opt-b",
            "Horizontal distance traveled during time of flight T = 2u sin(θ)/g is (u cos θ)T = u^2 sin(2θ)/g."),
        new(DemoSeedConstants.CmathSubjectId, "CMATH-U5", "Probability & Permutations", "Hard",
            "From a group of 5 students, in how many distinct ways can a committee of 3 students be chosen?",
            "10", "15", "20", "60", "opt-a",
            "Order does not matter for a committee: C(5,3) = 5! / (3! 2!) = 10.")
    ];

    public async Task SeedAsync(DemoSeedContext ctx)
    {
        if (!ctx.Options.EnableXactData)
        {
            return;
        }

        var ct = ctx.CancellationToken;
        var now = ctx.ReferenceNowUtc;
        var adminEmail = ctx.Admins.FirstOrDefault()?.Email ?? DemoSeedConstants.AdminDemoEmail;

        // 1. Approved ExternalQuestionSource
        var source = await EnsureSourceAsync(ctx, now, ct);
        ctx.XactSource = source;

        // 2. 20 Approved XactPastPapers across 5 years (2021-2025) & subjects/mediums
        await EnsurePastPapersAsync(ctx, source, now, ct);

        // 3. 300 Approved MCQ Concepts + Language-Specific Translations + AnswerKeys
        var questionsByPaper = await EnsureMcqBankAsync(ctx, source, adminEmail, now, ct);

        // 4. 15 Published Mock / Practice XactExams
        await EnsureExamsAsync(ctx, questionsByPaper, now, ct);

        // 5. 100 XactAttempts with server-consistent scoring & topic analytics
        await EnsureAttemptsAsync(ctx, now, ct);

        await db.SaveChangesAsync(ct);
    }

    private async Task<ExternalQuestionSource> EnsureSourceAsync(
        DemoSeedContext ctx,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var source = await db.ExternalQuestionSources
            .FirstOrDefaultAsync(s => s.ProviderCode == DemoSeedConstants.DemoSourceProviderCode, ct);

        if (source is null)
        {
            source = new ExternalQuestionSource
            {
                Id = DemoSeedConstants.GuidFor($"xact-source:{DemoSeedConstants.DemoSourceProviderCode}"),
                ProviderCode = DemoSeedConstants.DemoSourceProviderCode,
                DisplayName = "UR-GURU Demonstration Academic Question Bank",
                IsActive = true,
                PermissionStatus = "Approved",
                PermissionReference = "DEMO-RIGHTS-INTERNAL-2026",
                PermissionReviewedAtUtc = now.AddDays(-60),
                AllowedCachingPolicy = "SnapshotAllowed",
                CreatedAtUtc = now.AddDays(-60)
            };
            db.ExternalQuestionSources.Add(source);
            await db.SaveChangesAsync(ct);
            ctx.Track("ExternalQuestionSources", source.Id, true);
        }
        else
        {
            ctx.Track("ExternalQuestionSources", source.Id, false);
        }

        return source;
    }

    private async Task EnsurePastPapersAsync(
        DemoSeedContext ctx,
        ExternalQuestionSource source,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var years = new[] { 2021, 2022, 2023, 2024, 2025 };
        var subjectSpecs = new[]
        {
            (Id: DemoSeedConstants.BioSubjectId, Code: "BIO", Name: "Biology"),
            (Id: DemoSeedConstants.ChemSubjectId, Code: "CHEM", Name: "Chemistry"),
            (Id: DemoSeedConstants.PhysSubjectId, Code: "PHYS", Name: "Physics"),
            (Id: DemoSeedConstants.CmathSubjectId, Code: "CMATH", Name: "Combined Mathematics")
        };

        var targetPapers = Math.Clamp(ctx.Options.XactPastPaperCount, 4, 20);
        var createdIdx = 0;

        for (var y = 0; y < years.Length && createdIdx < targetPapers; y++)
        {
            for (var s = 0; s < subjectSpecs.Length && createdIdx < targetPapers; s++)
            {
                createdIdx++;
                var subj = subjectSpecs[s];
                var year = years[y];
                var medium = DemoSeedConstants.SupportedMediums[(y + s) % 3];
                var paperCode = $"DEMO-{subj.Code}-{year}-{medium[..2].ToUpperInvariant()}";

                var existing = await db.XactPastPapers
                    .FirstOrDefaultAsync(p => p.ExternalQuestionSourceId == source.Id && p.PaperCode == paperCode, ct);

                if (existing is null)
                {
                    existing = new XactPastPaper
                    {
                        Id = DemoSeedConstants.GuidFor($"xact-paper:{paperCode}"),
                        ExternalQuestionSourceId = source.Id,
                        PaperCode = paperCode,
                        Title = $"GCE A/L {subj.Name} {year} Demonstration Paper ({medium})",
                        SubjectId = subj.Id,
                        Year = year,
                        Medium = medium,
                        ExpectedQuestionCount = 15,
                        RightsStatus = "Approved",
                        RightsReference = $"DEMO-PAPER-{year}-{subj.Code}",
                        Attribution = "UR-GURU Original Demonstration Practice Bank",
                        IsActive = true,
                        CreatedAtUtc = now.AddDays(-45)
                    };
                    db.XactPastPapers.Add(existing);
                    ctx.Track("XactPastPapers", existing.Id, true);
                }
                else
                {
                    ctx.Track("XactPastPapers", existing.Id, false);
                }

                ctx.PastPapers.Add(existing);
            }
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task<Dictionary<Guid, List<(XactQuestionConcept Concept, XactQuestionTranslation Translation, XactAnswerKeyVersion AnswerKey)>>>
        EnsureMcqBankAsync(
            DemoSeedContext ctx,
            ExternalQuestionSource source,
            string adminEmail,
            DateTimeOffset now,
            CancellationToken ct)
    {
        var result = new Dictionary<Guid, List<(XactQuestionConcept, XactQuestionTranslation, XactAnswerKeyVersion)>>();
        var targetMcqs = Math.Clamp(ctx.Options.XactMcqCount, 20, 400);
        var perPaper = Math.Max(1, targetMcqs / Math.Max(1, ctx.PastPapers.Count));
        var createdMcqs = 0;

        foreach (var paper in ctx.PastPapers)
        {
            var templates = AcademicBank.Where(t => t.SubjectId == paper.SubjectId).ToArray();
            var list = new List<(XactQuestionConcept, XactQuestionTranslation, XactAnswerKeyVersion)>();
            result[paper.Id] = list;

            for (var qNum = 1; qNum <= perPaper && createdMcqs < targetMcqs; qNum++)
            {
                createdMcqs++;
                var tmpl = templates[(qNum - 1) % templates.Length];
                var canonicalKey = $"DEMO-Q-{paper.PaperCode}-{qNum:D3}";

                var concept = await db.XactQuestionConcepts
                    .FirstOrDefaultAsync(c => c.ExternalQuestionSourceId == source.Id && c.CanonicalQuestionKey == canonicalKey, ct);

                if (concept is not null)
                {
                    var tr = await db.XactQuestionTranslations
                        .FirstAsync(t => t.QuestionConceptId == concept.Id && t.Medium == paper.Medium, ct);
                    var ak = await db.XactAnswerKeyVersions
                        .FirstAsync(a => a.QuestionTranslationId == tr.Id && a.IsActive, ct);
                    ctx.Concepts.Add(concept);
                    list.Add((concept, tr, ak));
                    ctx.Track("XactMcqs", concept.Id, false);
                    continue;
                }

                var conceptId = DemoSeedConstants.GuidFor($"xact-concept:{canonicalKey}");
                concept = new XactQuestionConcept
                {
                    Id = conceptId,
                    ExternalQuestionSourceId = source.Id,
                    PastPaperId = paper.Id,
                    CanonicalQuestionKey = canonicalKey,
                    SubjectId = paper.SubjectId,
                    TopicId = tmpl.TopicId,
                    TopicName = tmpl.TopicName,
                    SourcePaperYear = paper.Year,
                    Difficulty = tmpl.Difficulty,
                    RightsStatus = "Approved",
                    Attribution = paper.Attribution,
                    IsActive = true,
                    CreatedAtUtc = now.AddDays(-40)
                };

                var mediumPrefix = paper.Medium switch
                {
                    "Tamil" => "[தமிழ் மாதிரி வினா]",
                    "Sinhala" => "[සිංහල ආදර්ශ ප්‍රශ්නය]",
                    _ => "[English Sample]"
                };

                var options = new[]
                {
                    new XactOptionDto("opt-a", tmpl.OptA),
                    new XactOptionDto("opt-b", tmpl.OptB),
                    new XactOptionDto("opt-c", tmpl.OptC),
                    new XactOptionDto("opt-d", tmpl.OptD)
                };

                var translation = new XactQuestionTranslation
                {
                    Id = DemoSeedConstants.GuidFor($"xact-tr:{canonicalKey}:{paper.Medium}"),
                    QuestionConceptId = conceptId,
                    TranslationKey = $"TR-{canonicalKey}",
                    VersionNumber = 1,
                    Medium = paper.Medium,
                    Stem = $"{mediumPrefix} ({paper.Year} Set {qNum:D2}) {tmpl.Stem}",
                    OptionsJson = JsonSerializer.Serialize(options, WebJson),
                    ApprovalStatus = "Approved",
                    ApprovedBy = adminEmail,
                    ApprovedAtUtc = now.AddDays(-39),
                    IsActive = true,
                    CreatedAtUtc = now.AddDays(-40)
                };

                var answerKey = new XactAnswerKeyVersion
                {
                    Id = DemoSeedConstants.GuidFor($"xact-ak:{canonicalKey}:{paper.Medium}"),
                    QuestionTranslationId = translation.Id,
                    AnswerKeyCode = $"AK-{canonicalKey}",
                    VersionNumber = 1,
                    CorrectOptionId = tmpl.CorrectOptionId,
                    WrittenExplanation = tmpl.Explanation,
                    ExplanationVideoReference = null,
                    ApprovalStatus = "Approved",
                    ApprovedBy = adminEmail,
                    ApprovedAtUtc = now.AddDays(-39),
                    IsActive = true,
                    CreatedAtUtc = now.AddDays(-40)
                };

                db.XactQuestionConcepts.Add(concept);
                db.XactQuestionTranslations.Add(translation);
                db.XactAnswerKeyVersions.Add(answerKey);

                ctx.Concepts.Add(concept);
                list.Add((concept, translation, answerKey));
                ctx.Track("XactMcqs", concept.Id, true);
            }
        }

        await db.SaveChangesAsync(ct);
        return result;
    }

    private async Task EnsureExamsAsync(
        DemoSeedContext ctx,
        Dictionary<Guid, List<(XactQuestionConcept Concept, XactQuestionTranslation Translation, XactAnswerKeyVersion AnswerKey)>> questionsByPaper,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var targetExams = Math.Clamp(ctx.Options.XactExamCount, 1, ctx.PastPapers.Count);
        var xactStudentId = ctx.Students
            .FirstOrDefault(s => string.Equals(s.User.Email, DemoSeedConstants.StudentXactEmail, StringComparison.OrdinalIgnoreCase))
            .Profile?.Id;
        var primaryStudentId = ctx.Students.FirstOrDefault().Profile?.Id;

        for (var i = 0; i < targetExams; i++)
        {
            var paper = ctx.PastPapers[i];
            if (!questionsByPaper.TryGetValue(paper.Id, out var bankItems) || bankItems.Count == 0)
            {
                continue;
            }

            var examId = DemoSeedConstants.GuidFor($"xact-mock-exam:{i + 1:D2}:{paper.PaperCode}");
            var existing = await db.XactExams
                .Include(e => e.Questions)
                .FirstOrDefaultAsync(e => e.Id == examId, ct);

            if (existing is not null)
            {
                ctx.XactExams.Add(existing);
                ctx.Track("XactExams", existing.Id, false);
                continue;
            }

            var isPractice = i % 3 == 0;
            var ownerStudentId = i % 2 == 0 ? xactStudentId ?? primaryStudentId : primaryStudentId;
            var slice = bankItems.Take(Math.Min(10, bankItems.Count)).ToList();
            const decimal marksPerCorrect = 2.00m;
            const decimal negativeMarks = 0.50m;

            var exam = new XactExam
            {
                Id = examId,
                ExamType = isPractice ? "Practice" : "Mock",
                SubjectId = paper.SubjectId,
                Medium = paper.Medium,
                OwnerStudentId = ownerStudentId,
                Title = isPractice
                    ? $"{paper.Title} - Timed Practice"
                    : $"UR-GURU Mock Examination #{i + 1:D2}: {paper.Title}",
                SourcePaperId = isPractice ? paper.Id.ToString() : null,
                SourcePaperYear = paper.Year,
                IsTimed = true,
                DurationMinutes = 30,
                QuestionCount = slice.Count,
                ScoringPolicyVersion = "XACT-POLICY-2026.1",
                MarksPerCorrect = marksPerCorrect,
                NegativeMarksPerIncorrect = negativeMarks,
                MaxScore = slice.Count * marksPerCorrect,
                RevealPolicy = "ScoreAndExplanationsAfterSubmit",
                GracePeriodSeconds = 5,
                AllowDifficultyFilter = true,
                Status = XactExamStatus.Published,
                CreatedAtUtc = now.AddDays(-(30 - i))
            };

            for (var pos = 0; pos < slice.Count; pos++)
            {
                var (concept, tr, ak) = slice[pos];
                exam.Questions.Add(new XactExamQuestion
                {
                    Id = DemoSeedConstants.GuidFor($"xact-exam-q:{examId:N}:{pos + 1}"),
                    ExamId = examId,
                    ExternalQuestionSourceId = concept.ExternalQuestionSourceId,
                    ExternalQuestionId = concept.CanonicalQuestionKey,
                    TranslationId = tr.TranslationKey,
                    TranslationVersion = tr.VersionNumber,
                    AnswerKeyVersionId = ak.AnswerKeyCode,
                    AnswerKeyVersion = ak.VersionNumber,
                    TopicId = concept.TopicId,
                    TopicName = concept.TopicName,
                    Difficulty = concept.Difficulty,
                    SourcePaperYear = concept.SourcePaperYear,
                    SourceAttribution = concept.Attribution,
                    StemSnapshot = tr.Stem,
                    OptionsJsonSnapshot = tr.OptionsJson,
                    CorrectOptionIdSnapshot = ak.CorrectOptionId,
                    WrittenExplanationSnapshot = ak.WrittenExplanation,
                    Position = pos + 1
                });
            }

            db.XactExams.Add(exam);
            ctx.XactExams.Add(exam);
            ctx.Track("XactExams", exam.Id, true);
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureAttemptsAsync(DemoSeedContext ctx, DateTimeOffset now, CancellationToken ct)
    {
        if (ctx.XactExams.Count == 0 || ctx.Students.Count == 0)
        {
            return;
        }

        var eligibleStudents = ctx.Students
            .Where(s => !string.Equals(s.User.Email, DemoSeedConstants.StudentNewEmail, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var xactChamp = eligibleStudents.FirstOrDefault(s =>
            string.Equals(s.User.Email, DemoSeedConstants.StudentXactEmail, StringComparison.OrdinalIgnoreCase));

        var targetAttempts = Math.Clamp(ctx.Options.XactAttemptCount, 1, 250);
        var attemptNo = 0;

        for (var round = 0; round < 5 && ctx.XactAttempts.Count < targetAttempts; round++)
        {
            for (var sIdx = 0; sIdx < eligibleStudents.Count && ctx.XactAttempts.Count < targetAttempts; sIdx++)
            {
                var student = round == 0 && sIdx < 6 && xactChamp.Profile is not null
                    ? xactChamp
                    : eligibleStudents[sIdx];

                var exam = ctx.XactExams[(sIdx + round) % ctx.XactExams.Count];
                attemptNo++;

                var attemptId = DemoSeedConstants.GuidFor($"xact-attempt:{attemptNo:D3}:{exam.Id:N}:{student.Profile.Id:N}");
                var existing = await db.XactAttempts.FirstOrDefaultAsync(a => a.Id == attemptId, ct);
                if (existing is not null)
                {
                    ctx.XactAttempts.Add(existing);
                    ctx.Track("XactAttempts", existing.Id, false);
                    continue;
                }

                var isInProgress = attemptNo > targetAttempts - 6;
                var isTimedOut = !isInProgress && attemptNo % 20 == 0;
                var status = isInProgress
                    ? XactAttemptStatus.InProgress
                    : isTimedOut
                        ? XactAttemptStatus.TimedOut
                        : attemptNo % 12 == 0
                            ? XactAttemptStatus.AutoSubmitted
                            : XactAttemptStatus.Submitted;

                var startedAt = isInProgress
                    ? now.AddMinutes(-10)
                    : now.AddDays(-(28 - (attemptNo % 27))).AddHours(-(attemptNo % 5));
                var deadlineAt = startedAt.AddMinutes(exam.DurationMinutes);
                var submittedAt = status == XactAttemptStatus.InProgress
                    ? (DateTimeOffset?)null
                    : status == XactAttemptStatus.TimedOut
                        ? deadlineAt
                        : startedAt.AddMinutes(18 + (attemptNo % 10));

                var orderedQs = exam.Questions.OrderBy(q => q.Position).ToList();
                var answers = new List<XactAttemptAnswer>();
                var correct = 0;
                var incorrect = 0;
                var unanswered = 0;
                decimal score = 0m;
                var topicStats = new Dictionary<string, (string Name, int Total, int C, int I, int U)>(StringComparer.Ordinal);

                // Higher accuracy for student.xact@example.com (~80-90%) & historical upward progression
                var isChamp = string.Equals(student.User.Email, DemoSeedConstants.StudentXactEmail, StringComparison.OrdinalIgnoreCase);
                var correctModulo = isChamp ? 8 : 5 + (round % 3);

                for (var qIdx = 0; qIdx < orderedQs.Count; qIdx++)
                {
                    var q = orderedQs[qIdx];
                    if (!topicStats.TryGetValue(q.TopicId, out var ts))
                    {
                        ts = (q.TopicName, 0, 0, 0, 0);
                    }

                    if (status == XactAttemptStatus.InProgress && qIdx >= orderedQs.Count / 2)
                    {
                        continue;
                    }

                    string? selectedOption;
                    bool? isCorrect = null;

                    if (status != XactAttemptStatus.InProgress && (qIdx + attemptNo) % 9 == 8)
                    {
                        // Left blank / unanswered
                        selectedOption = null;
                        unanswered++;
                        ts = (ts.Name, ts.Total + 1, ts.C, ts.I, ts.U + 1);
                    }
                    else if ((qIdx + attemptNo) % 10 < correctModulo)
                    {
                        selectedOption = q.CorrectOptionIdSnapshot;
                        isCorrect = status == XactAttemptStatus.InProgress ? null : true;
                        if (status != XactAttemptStatus.InProgress)
                        {
                            correct++;
                            score += exam.MarksPerCorrect;
                            ts = (ts.Name, ts.Total + 1, ts.C + 1, ts.I, ts.U);
                        }
                    }
                    else
                    {
                        selectedOption = q.CorrectOptionIdSnapshot == "opt-a" ? "opt-b" : "opt-a";
                        isCorrect = status == XactAttemptStatus.InProgress ? null : false;
                        if (status != XactAttemptStatus.InProgress)
                        {
                            incorrect++;
                            score -= exam.NegativeMarksPerIncorrect;
                            ts = (ts.Name, ts.Total + 1, ts.C, ts.I + 1, ts.U);
                        }
                    }

                    if (selectedOption is not null)
                    {
                        answers.Add(new XactAttemptAnswer
                        {
                            Id = DemoSeedConstants.GuidFor($"xact-ans:{attemptId:N}:{q.Id:N}"),
                            AttemptId = attemptId,
                            ExamQuestionId = q.Id,
                            SelectedOption = selectedOption,
                            SavedAtUtc = startedAt.AddMinutes(qIdx + 1),
                            LastClientSequence = qIdx + 1,
                            LastIdempotencyKey = $"demo-ans-{attemptId:N}-{qIdx + 1}",
                            IsCorrect = isCorrect
                        });
                    }

                    if (status != XactAttemptStatus.InProgress && selectedOption is null)
                    {
                        // Already counted in topicStats
                    }
                    if (status != XactAttemptStatus.InProgress)
                    {
                        topicStats[q.TopicId] = ts;
                    }
                }

                string? summaryJson = null;
                decimal? finalScore = null;
                if (status != XactAttemptStatus.InProgress)
                {
                    var breakdown = topicStats.Select(kvp => new XactTopicBreakdownDto(
                        TopicId: kvp.Key,
                        TopicName: kvp.Value.Name,
                        TotalQuestions: kvp.Value.Total,
                        CorrectCount: kvp.Value.C,
                        IncorrectCount: kvp.Value.I,
                        UnansweredCount: kvp.Value.U,
                        AccuracyPercent: kvp.Value.Total > 0 ? Math.Round(kvp.Value.C * 100m / kvp.Value.Total, 2) : null,
                        InsufficientSample: kvp.Value.Total < 3)).ToList();
                    summaryJson = JsonSerializer.Serialize(breakdown, WebJson);
                    finalScore = Math.Round(score, 2);
                }

                var attempt = new XactAttempt
                {
                    Id = attemptId,
                    ExamId = exam.Id,
                    StudentId = student.Profile.Id,
                    StartedAtUtc = startedAt,
                    DeadlineAtUtc = deadlineAt,
                    SubmittedAtUtc = submittedAt,
                    Status = status,
                    Score = finalScore,
                    MaxScore = exam.MaxScore,
                    PolicyVersionSnapshot = exam.ScoringPolicyVersion,
                    ScoringSummaryJson = summaryJson,
                    CorrectCount = correct,
                    IncorrectCount = incorrect,
                    UnansweredCount = unanswered,
                    Answers = answers
                };

                db.XactAttempts.Add(attempt);
                ctx.XactAttempts.Add(attempt);
                ctx.Track("XactAttempts", attempt.Id, true);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
