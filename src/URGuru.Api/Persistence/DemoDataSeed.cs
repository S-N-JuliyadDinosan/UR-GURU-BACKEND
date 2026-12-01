using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using URGuru.Api.Common;
using URGuru.Api.Identity;
using URGuru.Api.Payments;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Community.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.LiveSessions.Domain;
using URGuru.Modules.Notifications.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;

namespace URGuru.Api.Persistence;

/// <summary>
/// Development-only demo content so every screen has something realistic to show: approved tutors, students,
/// published classes with batches and weekly schedules, paid enrollments (order, payment, tutor earning, ledger),
/// past and upcoming live classes with attendance, forum threads, announcements and notifications.
/// Runs once: skipped when the marker tutor account already exists. All demo logins use <see cref="DevelopmentSeed.Password"/>.
/// </summary>
public static class DemoDataSeed
{
    public const string EmailDomain = "demo.urguru.local";
    private static readonly string MarkerEmail = $"kavitha@{EmailDomain}";
    private static readonly TimeSpan Colombo = TimeSpan.FromMinutes(330);

    private static readonly Guid Bio = Guid.Parse("66666666-6666-6666-6666-666666666661");
    private static readonly Guid Chem = Guid.Parse("66666666-6666-6666-6666-666666666662");
    private static readonly Guid Phys = Guid.Parse("66666666-6666-6666-6666-666666666663");
    private static readonly Guid CMath = Guid.Parse("66666666-6666-6666-6666-666666666664");
    private static readonly Guid BioStream = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid MathsStream = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private sealed record TutorSeed(string Key, string Name, bool Female, DateOnly Dob, string District, string Medium,
        string Subject, string Headline, string Bio, string Occupation, int ExperienceMonths, string Phone);

    private sealed record StudentSeed(string Key, string Name, int Grade, string Medium, string Stream, string School,
        string District);

    private sealed record BatchSeed(string Name, string Kind, (DayOfWeek Day, int Hour)[] Slots);

    private sealed record ClassSeed(string Tutor, string Title, int Grade, string Medium, string Subject,
        string Description, BatchSeed[] Batches);

    private static readonly TutorSeed[] Tutors =
    [
        new("kavitha", "Dr. Kavitha Rajendran", true, new(1984, 3, 14), "Jaffna", "Tamil", "CHEM",
            "A/L Chemistry specialist – 12 years of island-rank results",
            "PhD in Organic Chemistry (University of Peradeniya). I break every reaction mechanism into simple steps and finish each unit with past-paper drills.",
            "Senior lecturer", 144, "+94 77 412 3388"),
        new("nuwan", "Nuwan Jayasinghe", false, new(1987, 9, 2), "Kandy", "Sinhala", "CMATH",
            "Combined Maths made logical – Pure & Applied",
            "BSc Engineering (Moratuwa). Structured theory, then timed paper practice every week. Former Royal College visiting teacher.",
            "Engineer / part-time teacher", 96, "+94 71 556 0921"),
        new("fathima", "Fathima Rizwan", true, new(1990, 6, 21), "Colombo", "English", "BIO",
            "Biology with diagrams, mind-maps and MCQ tricks",
            "BSc (Hons) Molecular Biology. English-medium A/L Biology teacher focusing on understanding over rote learning.",
            "International school teacher", 84, "+94 76 210 4477"),
        new("sivakumar", "Sivakumar Thambirajah", false, new(1979, 11, 30), "Batticaloa", "Tamil", "PHYS",
            "Physics – concepts, calculations and practicals",
            "MSc Physics. 18 years teaching A/L Physics in the Eastern Province with a strong focus on structured essay answers.",
            "Government school teacher", 216, "+94 75 889 1203"),
        new("dilani", "Dilani Wickramasinghe", true, new(1992, 1, 17), "Galle", "Sinhala", "ICT",
            "A/L ICT – Python, databases and networking",
            "BSc Computer Science (Colombo). Hands-on coding in every lesson plus model-paper discussions.",
            "Software engineer", 60, "+94 70 334 9182"),
        new("arjun", "Arjun Mahendran", false, new(1989, 4, 8), "Colombo", "English", "CMATH",
            "English-medium Combined Maths paper class",
            "BSc Mathematics (Colombo). Weekly full-paper practice with marking-scheme style feedback.",
            "Actuarial analyst", 72, "+94 77 903 5561"),
    ];

    private static readonly ClassSeed[] Classes =
    [
        new("kavitha", "Organic Chemistry Masterclass", 13, "Tamil", "CHEM",
            "Complete A/L organic chemistry: mechanisms, conversions and structure identification with weekly past-paper practice.",
            [new("2026 Revision Batch", "Ongoing", [(DayOfWeek.Saturday, 8)]),
             new("2026 Theory Batch (completed)", "Completed", [(DayOfWeek.Sunday, 8)])]),
        new("kavitha", "Physical Chemistry Foundations", 12, "Tamil", "CHEM",
            "Atomic structure, energetics, kinetics and equilibrium for Grade 12 – built for a strong start to A/L.",
            [new("Weekday Batch", "Ongoing", [(DayOfWeek.Wednesday, 16)]),
             new("January Intake", "Scheduled", [(DayOfWeek.Saturday, 14)])]),
        new("nuwan", "Combined Maths – Pure Mathematics", 13, "Sinhala", "CMATH",
            "Functions, calculus, complex numbers and series with structured theory and timed problem sets.",
            [new("Saturday Batch", "Ongoing", [(DayOfWeek.Saturday, 9), (DayOfWeek.Tuesday, 18)])]),
        new("nuwan", "Applied Maths: Mechanics", 12, "Sinhala", "CMATH",
            "Kinematics, Newton's laws, work-energy and statics with worked past-paper questions.",
            [new("Sunday Batch", "Scheduled", [(DayOfWeek.Sunday, 9)])]),
        new("fathima", "Biology Theory & Past Papers", 13, "English", "BIO",
            "Unit-by-unit theory with diagrams, plus MCQ and structured-essay practice from 2015–2025 papers.",
            [new("Evening Batch", "Ongoing", [(DayOfWeek.Monday, 17), (DayOfWeek.Thursday, 17)])]),
        new("fathima", "Cell Biology & Genetics", 12, "English", "BIO",
            "Cell structure, biomolecules, cell division and Mendelian genetics for Grade 12.",
            [new("Weekend Batch", "Scheduled", [(DayOfWeek.Sunday, 15)])]),
        new("sivakumar", "Physics Unit-wise Revision", 13, "Tamil", "PHYS",
            "Mechanics, waves, electricity and modern physics – concept videos, calculations and practical questions.",
            [new("Friday Batch", "Ongoing", [(DayOfWeek.Friday, 16)])]),
        new("dilani", "ICT – Python Programming & Databases", 12, "Sinhala", "ICT",
            "Python from scratch, flowcharts, SQL and database design aligned to the A/L ICT syllabus.",
            [new("Weekday Batch", "Ongoing", [(DayOfWeek.Thursday, 18)])]),
        new("arjun", "Combined Maths Paper Class", 13, "English", "CMATH",
            "One full Combined Maths paper every week, discussed question by question with marking-scheme tips.",
            [new("Sunday Paper Batch", "Ongoing", [(DayOfWeek.Sunday, 13)])]),
    ];

    private static readonly StudentSeed[] Students =
    [
        new("tharushi", "Tharushi Perera", 13, "Sinhala", "MATHS", "Ananda College", "Colombo"),
        new("kasun", "Kasun Bandara", 13, "Sinhala", "MATHS", "Dharmaraja College", "Kandy"),
        new("sachini", "Sachini Fernando", 12, "Sinhala", "MATHS", "Visakha Vidyalaya", "Colombo"),
        new("pasindu", "Pasindu Rathnayake", 12, "Sinhala", "MATHS", "Richmond College", "Galle"),
        new("nethmi", "Nethmi Gunawardena", 12, "Sinhala", "BIO", "Sanghamitta Balika Vidyalaya", "Galle"),
        new("aravind", "Aravind Sivarajah", 13, "Tamil", "BIO", "Jaffna Hindu College", "Jaffna"),
        new("keerthana", "Keerthana Murugan", 13, "Tamil", "BIO", "Vembadi Girls' High School", "Jaffna"),
        new("thanush", "Thanushan Yogarajah", 13, "Tamil", "MATHS", "St. John's College", "Jaffna"),
        new("priya", "Priyanka Selvam", 12, "Tamil", "BIO", "Vincent Girls' High School", "Batticaloa"),
        new("kajan", "Kajan Nadarajah", 12, "Tamil", "MATHS", "Batticaloa Hindu College", "Batticaloa"),
        new("mathu", "Mathuja Kanagaratnam", 13, "Tamil", "MATHS", "Chundikuli Girls' College", "Jaffna"),
        new("aisha", "Aisha Nazeer", 13, "English", "BIO", "Muslim Ladies College", "Colombo"),
        new("dinuk", "Dinuk Senanayake", 13, "English", "MATHS", "Royal College", "Colombo"),
        new("hiruni", "Hiruni de Silva", 12, "English", "BIO", "Ladies' College", "Colombo"),
        new("rishard", "Rishard Hameed", 13, "English", "MATHS", "Zahira College", "Colombo"),
        new("senuri", "Senuri Abeysekara", 12, "English", "BIO", "Bishop's College", "Colombo"),
    ];

    public static async Task RunAsync(IServiceProvider services, ILogger logger)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<URGuruDbContext>();
        if (await db.Users.AnyAsync(u => u.NormalizedEmail == MarkerEmail.ToUpperInvariant())) return;
        var adminId = await db.Users.Where(u => u.NormalizedEmail == "ADMIN@URGURU.LOCAL").Select(u => (Guid?)u.Id)
            .SingleOrDefaultAsync();
        if (adminId is null)
        {
            logger.LogWarning("Demo data skipped: admin@urguru.local does not exist yet.");
            return;
        }

        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(Colombo).DateTime);
        var random = new Random(2026);
        // ICT is not part of the built-in seed (it is added by an admin), so classes for missing subjects are skipped.
        var subjects = await db.Subjects.Where(s => s.IsActive).ToDictionaryAsync(s => s.Code, s => s.Id);
        Guid SubjectId(string code) => subjects[code];

        async Task<ApplicationUser> CreateUser(string key, string name, string role, DateTimeOffset createdAt)
        {
            var email = $"{key}@{EmailDomain}";
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(), UserName = email, Email = email, FullName = name, EmailConfirmed = true,
                IsActive = true, SecurityStamp = Guid.NewGuid().ToString(), CreatedAtUtc = createdAt
            };
            var created = await users.CreateAsync(user, DevelopmentSeed.Password);
            if (!created.Succeeded)
                throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(user, role);
            return user;
        }

        // ---- Tutors (approved and publicly listed) ----
        var tutorProfiles = new Dictionary<string, (TeacherProfile Profile, Guid UserId)>();
        var serial = 1201;
        foreach (var t in Tutors)
        {
            var joined = now.AddDays(-random.Next(150, 300));
            var user = await CreateUser(t.Key, t.Name, UserRoles.Teacher, joined);
            var nic = $"{t.Dob.Year}{t.Dob.DayOfYear + (t.Female ? 500 : 0):000}{serial++:00000}";
            var profile = new TeacherProfile
            {
                Id = Guid.NewGuid(), UserId = user.Id, Headline = t.Headline, Bio = t.Bio, NicNumber = nic,
                DateOfBirth = t.Dob, NicCheckStatus = NicCheck.Evaluate(nic, t.Dob), ContactNumber = t.Phone,
                DistrictCity = t.District, CurrentOccupation = t.Occupation, ExperienceMonths = t.ExperienceMonths,
                TeachingMedium = t.Medium, ApplicationStage = "Approved", ApplicationVersion = 1,
                ApplicationSubmittedAtUtc = joined.AddDays(1), VerificationStatus = VerificationStatus.Approved,
                VerifiedAtUtc = joined.AddDays(9), VerifiedByAdminId = adminId, IsPubliclyListed = true,
                CreatedAtUtc = joined
            };
            db.TeacherProfiles.Add(profile);
            if (subjects.ContainsKey(t.Subject))
                db.TeacherApplicationSubjects.Add(new TeacherApplicationSubject
                    { TeacherProfileId = profile.Id, SubjectId = SubjectId(t.Subject) });
            tutorProfiles[t.Key] = (profile, user.Id);
        }

        // ---- Students ----
        var studentProfiles = new List<(StudentSeed Seed, StudentProfile Profile, Guid UserId)>();
        foreach (var s in Students)
        {
            var joined = now.AddDays(-random.Next(40, 120));
            var user = await CreateUser(s.Key, s.Name, UserRoles.Student, joined);
            var stream = s.Stream == "BIO" ? BioStream : MathsStream;
            var profile = new StudentProfile
            {
                Id = Guid.NewGuid(), UserId = user.Id, Grade = s.Grade, Medium = s.Medium, StreamId = stream,
                School = s.School, District = s.District, CreatedAtUtc = joined
            };
            db.StudentProfiles.Add(profile);
            Guid[] chosen = s.Stream == "BIO" ? [Bio, Chem, Phys] : [CMath, Chem, Phys];
            foreach (var subjectId in chosen)
                db.StudentSubjects.Add(new URGuru.Modules.Catalog.Domain.StudentSubject
                    { Id = Guid.NewGuid(), StudentProfileId = profile.Id, SubjectId = subjectId, EnrolledAtUtc = joined });
            studentProfiles.Add((s, profile, user.Id));
        }
        await db.SaveChangesAsync(); // assigns TE-/ST- codes

        // ---- Pricing ----
        var policy = await PaymentEndpoints.ActivePolicyAsync(db, now, CancellationToken.None);
        if (policy is null)
        {
            policy = new PricingPolicy
            {
                Id = Guid.NewGuid(), HourlyRate = 1600m, CommissionPercentage = 20m, MaximumBatchCapacity = 20,
                EffectiveFromUtc = now.AddDays(-200), IsActive = true, CreatedByAdminId = adminId.Value,
                CreatedAtUtc = now.AddDays(-200)
            };
            db.PricingPolicies.Add(policy);
        }

        // ---- Classes, batches, schedules ----
        var batches = new List<(ClassSeed Class, ClassOffering Offering, ClassBatch Batch, string Kind)>();
        foreach (var c in Classes.Where(c => subjects.ContainsKey(c.Subject)))
        {
            var created = now.AddDays(-random.Next(100, 140));
            var offering = new ClassOffering
            {
                Id = Guid.NewGuid(), TeacherProfileId = tutorProfiles[c.Tutor].Profile.Id, Title = c.Title,
                Description = c.Description, Grade = c.Grade, Medium = c.Medium, Status = ClassStatus.Published,
                CreatedAtUtc = created
            };
            offering.ClassSubjects.Add(new ClassSubject { ClassOfferingId = offering.Id, SubjectId = SubjectId(c.Subject) });
            foreach (var b in c.Batches)
            {
                var (starts, ends, status) = b.Kind switch
                {
                    "Ongoing" => (today.AddDays(-35), today.AddDays(63), BatchStatus.Ongoing),
                    "Scheduled" => (today.AddDays(7), today.AddDays(98), BatchStatus.Scheduled),
                    _ => (today.AddDays(-150), today.AddDays(-45), BatchStatus.Completed),
                };
                var batch = new ClassBatch
                {
                    Id = Guid.NewGuid(), ClassOfferingId = offering.Id, BatchName = b.Name, Capacity = 20,
                    Status = status, StartsOn = starts, EndsOn = ends, CreatedAtUtc = created.AddDays(1)
                };
                foreach (var (day, hour) in b.Slots)
                    batch.BatchSchedules.Add(new BatchSchedule
                    {
                        Id = Guid.NewGuid(), BatchId = batch.Id, DayOfWeek = day, StartTime = new TimeOnly(hour, 0),
                        EndTime = new TimeOnly(hour + 2, 0), EffectiveFrom = starts
                    });
                offering.ClassBatches.Add(batch);
                batches.Add((c, offering, batch, b.Kind));
            }
            db.ClassOfferings.Add(offering);
        }

        // ---- Enrollments with paid orders ----
        var enrolledByBatch = batches.ToDictionary(b => b.Batch.Id, _ => new List<(StudentProfile Profile, Guid UserId)>());
        foreach (var (seed, profile, userId) in studentProfiles)
        {
            var streamSubjects = seed.Stream == "BIO" ? new[] { "BIO", "CHEM", "PHYS" } : ["CMATH", "CHEM", "PHYS"];
            var eligible = batches.Where(b => b.Class.Grade == seed.Grade && b.Class.Medium == seed.Medium &&
                                              streamSubjects.Contains(b.Class.Subject) &&
                                              enrolledByBatch[b.Batch.Id].Count < b.Batch.Capacity).ToList();
            // ICT is an elective: Sinhala-medium Grade 12 maths students also take it.
            if (seed.Grade == 12 && seed.Medium == "Sinhala")
                eligible.AddRange(batches.Where(b => b.Class.Subject == "ICT"));
            foreach (var b in eligible.Take(3))
            {
                var enrolledAt = b.Kind switch
                {
                    "Ongoing" => now.AddDays(-35 - random.Next(1, 10)),
                    "Scheduled" => now.AddDays(-random.Next(0, 6)).AddHours(-random.Next(1, 20)),
                    _ => now.AddDays(-150 - random.Next(1, 10)),
                };
                var hours = PaymentEndpoints.BillableHours(b.Batch, b.Batch.BatchSchedules);
                var amount = Math.Round(policy.HourlyRate * hours, 2, MidpointRounding.AwayFromZero);
                var order = new Order
                {
                    Id = Guid.NewGuid(), StudentId = profile.Id, BatchId = b.Batch.Id, PricingPolicyId = policy.Id,
                    HourlyRateSnapshot = policy.HourlyRate, BillableHoursSnapshot = hours, Amount = amount,
                    CurrencyCode = "LKR", Status = OrderStatus.Paid, CreatedAtUtc = enrolledAt.AddMinutes(-6),
                    ExpiresAtUtc = enrolledAt.AddMinutes(9)
                };
                var payment = new Payment
                {
                    Id = Guid.NewGuid(), OrderId = order.Id, ProviderName = "PayHere",
                    ProviderTransactionId = $"DEMO-{Guid.NewGuid():N}"[..24], Amount = amount, CurrencyCode = "LKR",
                    Status = PaymentStatus.Completed, VerifiedAtUtc = enrolledAt, CreatedAtUtc = enrolledAt.AddMinutes(-5)
                };
                payment.PaymentEvents.Add(new PaymentEvent
                {
                    Id = Guid.NewGuid(), PaymentId = payment.Id, ProviderName = "PayHere",
                    ProviderEventId = $"DEMO-EVT-{Guid.NewGuid():N}"[..28], EventType = "payment.completed",
                    ReceivedAtUtc = enrolledAt, ProcessedAtUtc = enrolledAt,
                    ProcessingStatus = PaymentEventProcessingStatus.Processed
                });
                order.Payments.Add(payment);
                db.Orders.Add(order);
                db.BatchSeatReservations.Add(new BatchSeatReservation
                {
                    Id = Guid.NewGuid(), StudentId = profile.Id, BatchId = b.Batch.Id, OrderId = order.Id,
                    Status = SeatReservationStatus.Confirmed, ExpiresAtUtc = enrolledAt.AddMinutes(9),
                    CreatedAtUtc = order.CreatedAtUtc
                });
                var completed = b.Kind == "Completed";
                db.Enrollments.Add(new Enrollment
                {
                    Id = Guid.NewGuid(), StudentId = profile.Id, BatchId = b.Batch.Id, OrderId = order.Id,
                    Status = completed ? EnrollmentStatus.Completed : EnrollmentStatus.Active,
                    AccessStartsAtUtc = enrolledAt, EnrolledAtUtc = enrolledAt,
                    AccessEndsAtUtc = completed ? Local(b.Batch.EndsOn, 23) : null
                });
                var commission = Math.Round(amount * policy.CommissionPercentage / 100m, 2, MidpointRounding.AwayFromZero);
                db.TeacherEarnings.Add(new TeacherEarning
                {
                    Id = Guid.NewGuid(), TeacherProfileId = b.Offering.TeacherProfileId, BatchId = b.Batch.Id,
                    OrderId = order.Id, EligibleCompletedHours = hours, GrossAmount = amount, CommissionAmount = commission,
                    NetAmount = amount - commission, CalculatedAtUtc = enrolledAt,
                    Status = completed ? TeacherEarningStatus.EligibleForPayout : TeacherEarningStatus.Accrued
                });
                db.Post("Order", order.Id, enrolledAt,
                    (LedgerAccounts.GatewayClearing, amount, 0),
                    (LedgerAccounts.TeacherPayable, 0, amount - commission),
                    (LedgerAccounts.PlatformCommission, 0, commission));
                db.Notify(userId, "EnrollmentConfirmed", $"Enrolled: {b.Offering.Title}",
                    $"Payment verified. You are enrolled in '{b.Batch.BatchName}'.", "ClassBatch", b.Batch.Id, enrolledAt);
                db.Notify(tutorProfiles[b.Class.Tutor].UserId, "NewEnrollment", "New student enrolled",
                    $"A student enrolled in '{b.Batch.BatchName}'.", "ClassBatch", b.Batch.Id, enrolledAt);
                enrolledByBatch[b.Batch.Id].Add((profile, userId));
            }
        }

        // ---- Live sessions: past ones completed with attendance, the next two weeks scheduled ----
        var horizon = today.AddDays(14);
        foreach (var b in batches)
        {
            var lesson = 1;
            var last = b.Batch.EndsOn < horizon ? b.Batch.EndsOn : horizon;
            for (var day = b.Batch.StartsOn; day <= last; day = day.AddDays(1))
                foreach (var slot in b.Batch.BatchSchedules.Where(s => s.DayOfWeek == day.DayOfWeek))
                {
                    var start = Local(day, slot.StartTime.Hour);
                    var end = start.AddHours(2);
                    var past = end < now;
                    var session = new LiveSession
                    {
                        Id = Guid.NewGuid(), BatchId = b.Batch.Id, Title = $"{b.Offering.Title} – Lesson {lesson}",
                        Description = $"Lesson {lesson} of {b.Batch.BatchName}.", ScheduledStartAtUtc = start,
                        ScheduledEndAtUtc = end, ProviderName = "LiveKit",
                        ProviderSessionId = past ? $"demo-room-{Guid.NewGuid():N}"[..24] : null,
                        Status = past ? LiveSessionStatus.Completed : LiveSessionStatus.Scheduled,
                        ActualStartAtUtc = past ? start.AddMinutes(random.Next(0, 4)) : null,
                        ActualEndAtUtc = past ? end.AddMinutes(random.Next(-3, 6)) : null,
                        CreatedAtUtc = b.Batch.CreatedAtUtc
                    };
                    if (past)
                        foreach (var (student, _) in enrolledByBatch[b.Batch.Id])
                        {
                            if (random.NextDouble() > 0.85) continue; // ~85% attendance
                            var joined = session.ActualStartAtUtc!.Value.AddMinutes(random.Next(0, 12));
                            var left = session.ActualEndAtUtc!.Value.AddMinutes(-random.Next(0, 8));
                            session.Attendances.Add(new LiveAttendance
                            {
                                Id = Guid.NewGuid(), LiveSessionId = session.Id, StudentId = student.Id,
                                JoinedAtUtc = joined, LeftAtUtc = left, DurationSeconds = (int)(left - joined).TotalSeconds
                            });
                        }
                    db.LiveSessions.Add(session);
                    lesson++;
                    if (!past && start < now.AddDays(3))
                        foreach (var (_, userId) in enrolledByBatch[b.Batch.Id])
                            db.Notify(userId, "LiveSessionScheduled", $"Upcoming live class: {session.Title}",
                                $"Starts {start.ToOffset(Colombo):ddd dd MMM, h:mm tt} (Sri Lanka time).",
                                "LiveSession", session.Id, now.AddHours(-random.Next(2, 30)));
                }
        }

        // ---- Community forum ----
        var studentUser = studentProfiles.ToDictionary(s => s.Seed.Key, s => s.UserId);
        var tutorUser = tutorProfiles.ToDictionary(t => t.Key, t => t.Value.UserId);
        (Guid Subject, Guid Author, string Title, string Content, (Guid Author, string Text)[] Replies)[] threads =
        [
            (Chem, studentUser["aravind"], "SN1 vs SN2 – how do I decide quickly in MCQs?",
                "In past papers I keep mixing up when a haloalkane goes through SN1 or SN2. Is there a quick checklist?",
                [(tutorUser["kavitha"], "Check three things: the carbon type (3° favours SN1), the nucleophile strength and the solvent. We'll do a 10-question drill on Saturday."),
                 (studentUser["keerthana"], "The tertiary-carbon rule helped me a lot. Thanks, Miss!")]),
            (CMath, studentUser["tharushi"], "Integration by parts – choosing u and dv",
                "Is there a rule for which part to take as u? I always pick the wrong one.",
                [(tutorUser["nuwan"], "Use LIATE: Log, Inverse trig, Algebraic, Trig, Exponential. Take u from whichever comes first."),
                 (studentUser["kasun"], "LIATE works for almost every past-paper question I tried.")]),
            (Bio, studentUser["aisha"], "Best way to remember the stages of meiosis?",
                "Any tips for prophase I sub-stages? Leptotene, zygotene... I always forget the order.",
                [(tutorUser["fathima"], "Try 'Lazy Zebras Pack Dinner Daily' – Leptotene, Zygotene, Pachytene, Diplotene, Diakinesis. I'll share a diagram in Thursday's class.")]),
            (Phys, studentUser["thanush"], "Kirchhoff's laws question from the 2023 paper",
                "Q7(b) gives three loops. Do I need all three loop equations or are two enough?",
                [(tutorUser["sivakumar"], "With two unknown loop currents, two independent loop equations are enough – the third one is a good check of your answer.")]),
            (CMath, studentUser["dinuk"], "Study plan for the last 3 months before the exam",
                "How many full papers per week is realistic alongside school?",
                [(tutorUser["arjun"], "Two full papers a week under exam timing, plus fixing every mistake from them, works well for most students."),
                 (studentUser["rishard"], "I'm doing the Sunday paper class plus one paper at home – it's manageable.")]),
        ];
        foreach (var (subject, author, title, content, replies) in threads)
        {
            var posted = now.AddDays(-random.Next(3, 25)).AddHours(-random.Next(0, 12));
            var post = new ForumPost
            {
                Id = Guid.NewGuid(), SubjectId = subject, AuthorUserId = author, Title = title, Content = content,
                Status = ForumStatus.Active, CreatedAtUtc = posted
            };
            var at = posted;
            foreach (var (replyAuthor, text) in replies)
            {
                at = at.AddHours(random.Next(2, 20));
                post.Comments.Add(new ForumComment
                {
                    Id = Guid.NewGuid(), ForumPostId = post.Id, AuthorUserId = replyAuthor, Content = text,
                    Status = ForumStatus.Active, CreatedAtUtc = at
                });
            }
            db.ForumPosts.Add(post);
        }

        // ---- Announcements ----
        var allStudentUsers = studentProfiles.Select(s => s.UserId).ToList();
        var allTutorUsers = tutorProfiles.Values.Select(t => t.UserId).ToList();
        void Announce(string title, string body, string audience, DateTimeOffset at, List<Guid> recipients)
        {
            var a = new Announcement
            {
                Id = Guid.NewGuid(), Title = title, Body = body, Audience = audience,
                Status = AnnouncementStatus.Published, CreatedByUserId = adminId.Value, CreatedAtUtc = at.AddHours(-1),
                PublishedAtUtc = at, RecipientCount = recipients.Count
            };
            db.Announcements.Add(a);
            foreach (var userId in recipients)
                db.Notify(userId, "Announcement", title, body, "Announcement", a.Id, at);
        }
        Announce("Welcome to UR GURU live classes!",
            "Join your live classes from the 'My Classes' page. Recordings of missed lessons are discussed in the next session.",
            "All", now.AddDays(-30), [.. allStudentUsers, .. allTutorUsers]);
        Announce("A/L 2026 exam timetable released",
            "The Department of Examinations has published the A/L timetable. Your tutors will adjust revision plans accordingly.",
            "Students", now.AddDays(-6), allStudentUsers);
        Announce("Payout schedule for December",
            "Tutor earnings from completed batches will be paid on 15 December. Please confirm your bank details.",
            "Tutors", now.AddDays(-2), allTutorUsers);

        // Some older notifications are already read.
        foreach (var n in db.ChangeTracker.Entries<Notification>().Select(e => e.Entity)
                     .Where(n => n.CreatedAtUtc < now.AddDays(-7)))
        {
            n.IsRead = true;
            n.ReadAtUtc = n.CreatedAtUtc.AddHours(random.Next(1, 30));
        }

        db.Audit(adminId, "DemoDataSeeded", "System", Guid.Empty,
            $"Development demo data added: {Tutors.Length} tutors, {Students.Length} students, {Classes.Length} classes.", at: now);
        await db.SaveChangesAsync();
        logger.LogWarning("Demo data added: {Tutors} tutors and {Students} students (logins <name>@{Domain}, password {Password}).",
            Tutors.Length, Students.Length, EmailDomain, DevelopmentSeed.Password);
    }

    private static DateTimeOffset Local(DateOnly day, int hour) =>
        new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), Colombo).ToUniversalTime();
}
