using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using URGuru.Api.Admin;
using URGuru.Api.Classes;
using URGuru.Api.Identity;
using URGuru.Api.Payments;
using URGuru.Api.Persistence;
using URGuru.BuildingBlocks.Security;
using URGuru.Integrations.Payments;
using URGuru.Modules.Classes.Domain;
using URGuru.Modules.Commerce.Domain;
using URGuru.Modules.Identity.Domain;
using URGuru.Modules.Media.Domain;
using URGuru.Modules.Payouts.Domain;
using URGuru.Modules.Profiles.Domain;
using Xunit;

namespace URGuru.IntegrationTests;

public sealed class PaymentsFlowTests
{
    [Fact]
    public async Task Tutor_rate_matches_the_public_batch_quote_and_new_checkout_order()
    {
        using var host = new AuthFlowTests.AuthHost();
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var (_, _, teacherId, _, batchId, _) = await SeedPublishedBatchAndPricingAsync(host, client, hourlyRate: 1250m);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            var offering = await db.ClassOfferings.SingleAsync(c => c.TeacherProfileId == teacherId);
            offering.ProposedHourlyRate = 500;
            await db.SaveChangesAsync();
        }

        var batch = await client.GetFromJsonAsync<PublicBatchDetailResponse>($"/api/v1/batches/{batchId}");
        Assert.NotNull(batch);
        Assert.Equal(500m, batch.Pricing.HourlyRate);
        Assert.Equal(2000m, batch.Pricing.CalculatedFee);
        Assert.Equal(2, batch.SessionDates!.Count);
        Assert.All(batch.SessionDates, date => Assert.Equal(batch.Schedules.Single().DayOfWeek, date.Date.DayOfWeek.ToString()));

        var studentToken = await RegisterStudentAndLoginAsync(client, host, "tutor-quote@example.test");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var response = await client.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
        Assert.NotNull(order);
        Assert.Equal(batch.Pricing.CalculatedFee, order.SubtotalAmount);
        Assert.Equal(500m, Assert.Single(order.LineItems).HourlyRate);
    }

    private const string SandboxMerchantId = "1218888";
    private const string SandboxSecret = "SYNTHETIC_PAYHERE_SANDBOX_SECRET_FOR_TESTS_ONLY";
    private static readonly Guid BioStreamId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid BioSubjectId = Guid.Parse("66666666-6666-6666-6666-666666666661");

    private static Action<IServiceCollection> ConfigurePayHereSandbox(
        bool commissionApproved = false,
        bool earningsImmediateEligible = false,
        int reservationMinutes = 15)
    {
        return services =>
        {
            services.PostConfigure<PayHereOptions>(o =>
            {
                o.UseSandbox = true;
                o.AllowLiveMode = false;
                o.SandboxCheckoutUrl = "https://sandbox.payhere.lk/pay/checkout";
                o.MerchantId = SandboxMerchantId;
                o.MerchantSecret = SandboxSecret;
                o.NotifyUrl = "https://dev-tunnel.urguru.test/api/v1/payments/gateway/webhook";
                o.ReturnUrl = "http://localhost:4200/student/payments?screen=PY-02";
                o.CancelUrl = "http://localhost:4200/student/payments?screen=PY-01&cancelled=1";
            });
            services.PostConfigure<CommercePolicyOptions>(p =>
            {
                p.SeatReservationMinutes = reservationMinutes;
                p.CommissionPolicyApproved = commissionApproved;
                p.EarningsImmediatelyEligibleForPayout = earningsImmediateEligible;
            });
        };
    }

    private static FormUrlEncodedContent CreateSignedWebhookForm(
        Guid orderId,
        string providerPaymentId,
        string amountFormatted,
        string currency,
        int statusCode,
        string merchantId = SandboxMerchantId,
        string secret = SandboxSecret,
        string? overrideSig = null,
        string? custom1 = null)
    {
        var statusStr = statusCode.ToString();
        var sig = overrideSig ?? PayHerePaymentGateway.ComputeNotificationSignature(
            merchantId, orderId.ToString("D"), amountFormatted, currency, statusStr, secret);

        var pairs = new List<KeyValuePair<string, string>>
        {
            new("merchant_id", merchantId),
            new("order_id", orderId.ToString("D")),
            new("payment_id", providerPaymentId),
            new("payhere_amount", amountFormatted),
            new("payhere_currency", currency),
            new("status_code", statusStr),
            new("md5sig", sig),
            new("method", "VISA"),
            new("status_message", $"Sandbox status {statusCode}")
        };
        if (custom1 is not null) pairs.Add(new("custom_1", custom1));
        return new FormUrlEncodedContent(pairs);
    }

    private static async Task<(Guid AdminUserId, string AdminToken, Guid TeacherProfileId, string TeacherToken, Guid BatchId, Guid DemoId)>
        SeedPublishedBatchAndPricingAsync(
            AuthFlowTests.AuthHost host,
            HttpClient client,
            int capacity = 2,
            decimal hourlyRate = 1000m,
            decimal commissionPct = 20m)
    {
        Guid adminUserId;
        Guid teacherUserId;
        Guid teacherProfileId = Guid.NewGuid();
        Guid classId = Guid.NewGuid();
        Guid batchId = Guid.NewGuid();
        Guid demoId = Guid.NewGuid();

        using (var scope = host.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();

            var admin = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = "pay.admin@example.test",
                UserName = "pay.admin@example.test",
                FullName = "Finance Admin",
                EmailConfirmed = true,
                IsActive = true
            };
            Assert.True((await users.CreateAsync(admin, "Valid!Pass123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(admin, UserRoles.Admin)).Succeeded);
            adminUserId = admin.Id;

            var teacherUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                Email = "pay.teacher@example.test",
                UserName = "pay.teacher@example.test",
                FullName = "Dr. Arjuna Perera",
                EmailConfirmed = true,
                IsActive = true
            };
            Assert.True((await users.CreateAsync(teacherUser, "Valid!Pass123")).Succeeded);
            Assert.True((await users.AddToRoleAsync(teacherUser, UserRoles.Teacher)).Succeeded);
            teacherUserId = teacherUser.Id;

            db.TeacherProfiles.Add(new TeacherProfile
            {
                Id = teacherProfileId,
                UserId = teacherUserId,
                Headline = "Biology A/L Specialist",
                NicNumber = "198812345678",
                VerificationStatus = VerificationStatus.Approved,
                IsPublished = true
            });

            var now = host.Clock.GetUtcNow();
            var startsOn = DateOnly.FromDateTime(now.UtcDateTime.AddDays(1));
            // 14-day window -> exactly 2 Mondays -> 2 sessions * 2 hours = 4.00 billable hours
            var endsOn = startsOn.AddDays(13);

            db.PricingPolicies.Add(new PricingPolicy
            {
                Id = Guid.NewGuid(),
                HourlyRate = hourlyRate,
                CommissionPercentage = commissionPct,
                MaximumBatchCapacity = 20,
                EffectiveFromUtc = now.AddDays(-5),
                IsActive = true,
                CreatedByAdminId = adminUserId,
                CreatedAtUtc = now.AddDays(-5)
            });

            var offering = new ClassOffering
            {
                Id = classId,
                TeacherProfileId = teacherProfileId,
                Title = "G.C.E. A/L Biology Masterclass",
                Description = "Cell biology & genetics",
                Grade = 12,
                Medium = "English",
                Status = ClassStatus.Published,
                CreatedAtUtc = now
            };
            db.ClassOfferings.Add(offering);
            db.ClassSubjects.Add(new ClassSubject { ClassOfferingId = classId, SubjectId = BioSubjectId });

            var batch = new ClassBatch
            {
                Id = batchId,
                ClassOfferingId = classId,
                BatchName = "Batch 2027 Weekday",
                Capacity = capacity,
                Status = BatchStatus.Scheduled,
                StartsOn = startsOn,
                EndsOn = endsOn,
                CreatedAtUtc = now
            };
            db.ClassBatches.Add(batch);
            db.BatchSchedules.Add(new BatchSchedule
            {
                Id = Guid.NewGuid(),
                BatchId = batchId,
                DayOfWeek = startsOn.DayOfWeek,
                StartTime = new TimeOnly(16, 0),
                EndTime = new TimeOnly(18, 0), // 2.0h per session * 2 weeks = 4.0h
                TimeZoneId = "Asia/Colombo",
                EffectiveFrom = startsOn,
                EffectiveTo = endsOn
            });

            db.DemoVideos.Add(new DemoVideo
            {
                Id = demoId,
                TeacherProfileId = teacherProfileId,
                ClassOfferingId = classId,
                Title = "Free Biology Demo",
                Description = "Free preview",
                ContentType = "video/mp4",
                SecureStorageKey = "demos/free-bio.mp4",
                FileSizeBytes = 1024,
                DurationSeconds = 120,
                RightsDeclared = true,
                ModerationStatus = DemoVideoModerationStatus.Approved,
                ProcessingStatus = DemoVideoProcessingStatus.Ready,
                CreatedAtUtc = now
            });

            await db.SaveChangesAsync();
        }

        var adminToken = (await AuthFlowTests.Login(client, "pay.admin@example.test", "Valid!Pass123")).AccessToken;
        var teacherToken = (await AuthFlowTests.Login(client, "pay.teacher@example.test", "Valid!Pass123")).AccessToken;

        return (adminUserId, adminToken, teacherProfileId, teacherToken, batchId, demoId);
    }

    private static async Task<string> RegisterStudentAndLoginAsync(
        HttpClient client,
        AuthFlowTests.AuthHost host,
        string email)
    {
        var req = new RegisterStudentRequest(email, "Valid!Pass123", "Student Buyer", 12, "English", BioStreamId, "Royal College", "Colombo");
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/register/student", req)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/auth/verify-contact",
            new VerifyEmailRequest(email, host.Email.VerificationToken!))).StatusCode);
        return (await AuthFlowTests.Login(client, email, "Valid!Pass123")).AccessToken;
    }

    [Fact]
    public async Task Full_PayHere_sandbox_checkout_webhook_idempotency_receipt_refund_teacher_and_admin_finance_work_end_to_end()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigurePayHereSandbox(
            commissionApproved: true,
            earningsImmediateEligible: true));
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var (_, adminToken, teacherId, teacherToken, batchId, demoId) =
            await SeedPublishedBatchAndPricingAsync(host, client, capacity: 2, hourlyRate: 1000m, commissionPct: 20m);
        var student1Token = await RegisterStudentAndLoginAsync(client, host, "buyer1@example.test");
        var student2Token = await RegisterStudentAndLoginAsync(client, host, "buyer2@example.test");

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student1Token);

        // Free demo preview must NEVER create a paid order or entitlement (422)
        var demoResp = await client.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(demoId));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, demoResp.StatusCode);

        // Malicious client-supplied "amount": 1.00 is ignored; server computes 4.0h * 1000 = 4000.00 LKR
        var rawCreate = new StringContent(
            $$"""{"batchId":"{{batchId}}","amount":1.00,"hourlyRate":1.00,"clientRequestId":"req-s1-1"}""",
            Encoding.UTF8,
            "application/json");
        var orderResp = await client.PostAsync("/api/v1/checkout/orders", rawCreate);
        Assert.Equal(HttpStatusCode.Created, orderResp.StatusCode);
        var order = await orderResp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
        Assert.NotNull(order);
        Assert.Equal(4000.00m, order.TotalAmount);
        Assert.Equal("LKR", order.CurrencyCode);
        Assert.Equal("Pending", order.SeatReservationStatus);

        // Duplicate order creation for same student+batch resumes existing order without consuming a second seat
        var dupOrderResp = await client.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId));
        Assert.Equal(HttpStatusCode.OK, dupOrderResp.StatusCode);
        var dupOrder = await dupOrderResp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
        Assert.Equal(order.OrderId, dupOrder!.OrderId);
        Assert.True(dupOrder.ResumedExistingOrder);

        // MVP-07-002: Owner reads order; other student gets 403 Forbidden
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/checkout/orders/{order.OrderId}")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student2Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/checkout/orders/{order.OrderId}")).StatusCode);

        // MVP-07-003: Initiate PayHere Sandbox Checkout (never leaks secret)
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student1Token);
        var initResp = await client.PostAsync($"/api/v1/payments/{order.OrderId}/initiate", null);
        Assert.Equal(HttpStatusCode.OK, initResp.StatusCode);
        var rawInitJson = await initResp.Content.ReadAsStringAsync();
        Assert.DoesNotContain(SandboxSecret, rawInitJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("merchant_secret", rawInitJson, StringComparison.OrdinalIgnoreCase);

        var initDto = await initResp.Content.ReadFromJsonAsync<PaymentInitiationResponse>();
        Assert.NotNull(initDto);
        Assert.True(initDto.IsSandbox);
        Assert.Equal("https://sandbox.payhere.lk/pay/checkout", initDto.CheckoutUrl);
        Assert.Equal("4000.00", initDto.FormFields["amount"]);

        // Return URL / status check BEFORE webhook NEVER activates enrollment or receipt
        var preStatus = await client.GetFromJsonAsync<PaymentStatusResponse>($"/api/v1/payments/{initDto.PaymentId}/status");
        Assert.Equal("Pending", preStatus!.PaymentStatus);
        Assert.False(preStatus.EnrollmentActive);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync($"/api/v1/payments/{initDto.PaymentId}/receipt")).StatusCode);

        // MVP-07-004 Negative webhook checks: forged signature, wrong merchant, wrong amount, wrong currency, unknown order
        using var anonClient = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        Assert.Equal(HttpStatusCode.BadRequest, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "4000.00", "LKR", 2, overrideSig: "00000000000000000000000000000000"))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "4000.00", "LKR", 2, merchantId: "9999999"))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "3999.00", "LKR", 2))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "4000.00", "USD", 2))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(Guid.NewGuid(), "PH-TX-100", "4000.00", "LKR", 2))).StatusCode);

        // Verify none of the invalid webhooks granted enrollment
        var afterForged = await client.GetFromJsonAsync<PaymentStatusResponse>($"/api/v1/payments/{initDto.PaymentId}/status");
        Assert.False(afterForged!.EnrollmentActive);

        // Pending webhook (status_code = 0) -> processed cleanly, still not enrolled
        var pendingWh = await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "4000.00", "LKR", 0, custom1: initDto.PaymentId.ToString("D")));
        Assert.Equal(HttpStatusCode.OK, pendingWh.StatusCode);
        Assert.False((await client.GetFromJsonAsync<PaymentStatusResponse>($"/api/v1/payments/{initDto.PaymentId}/status"))!.EnrollmentActive);

        // Authentic Success webhook (status_code = 2) -> activates enrollment, confirms seat, writes balanced ledger + TeacherEarning
        var successWh1 = await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "4000.00", "LKR", 2, custom1: initDto.PaymentId.ToString("D")));
        Assert.Equal(HttpStatusCode.OK, successWh1.StatusCode);

        // Duplicate replay of exact same webhook -> idempotent 200 Duplicate=true, still 1 enrollment & 1 ledger set
        var successWh2 = await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(order.OrderId, "PH-TX-100", "4000.00", "LKR", 2, custom1: initDto.PaymentId.ToString("D")));
        Assert.Equal(HttpStatusCode.OK, successWh2.StatusCode);
        var dupAck = await successWh2.Content.ReadFromJsonAsync<PaymentWebhookAckResponse>();
        Assert.True(dupAck!.Duplicate);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(1, await db.Enrollments.CountAsync(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active));
            Assert.Equal(1, await db.TeacherEarnings.CountAsync(e => e.OrderId == order.OrderId));
            var paymentLedger = await db.FinancialLedgerEntries.Where(l => l.SourceType == "Payment" && l.SourceId == initDto.PaymentId).ToListAsync();
            Assert.Equal(5, paymentLedger.Count); // Cash/GMV + GMV allocation to Commission(800) & TeacherPayable(3200)
            Assert.Equal(paymentLedger.Sum(l => l.DebitAmount), paymentLedger.Sum(l => l.CreditAmount));
        }

        // MVP-07-005, MVP-07-006, MVP-07-007: Status, History, Receipt + RBAC
        var postStatus = await client.GetFromJsonAsync<PaymentStatusResponse>($"/api/v1/payments/{initDto.PaymentId}/status");
        Assert.True(postStatus!.EnrollmentActive);
        Assert.Equal("Completed", postStatus.PaymentStatus);

        var myPayments = await client.GetFromJsonAsync<PaymentsPagedResult<StudentPaymentHistoryItemDto>>("/api/v1/students/me/payments");
        Assert.Single(myPayments!.Items);
        Assert.True(myPayments.Items[0].ReceiptAvailable);
        Assert.True(myPayments.Items[0].CanRequestRefund);

        var receipt = await client.GetFromJsonAsync<PaymentReceiptResponse>($"/api/v1/payments/{initDto.PaymentId}/receipt");
        Assert.Equal(4000.00m, receipt!.TotalAmount);
        Assert.StartsWith("URG-RCP-", receipt.ReceiptNumber);

        // Other student gets 403 on status & receipt; Admin gets 200
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student2Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/payments/{initDto.PaymentId}/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/v1/payments/{initDto.PaymentId}/receipt")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/payments/{initDto.PaymentId}/status")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/payments/{initDto.PaymentId}/receipt")).StatusCode);

        // MVP-07-010 & MVP-07-011: Teacher earnings & manual payout instruction visibility
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var teacherEarnings = await client.GetFromJsonAsync<TeacherEarningsSummaryResponse>("/api/v1/teacher/me/earnings");
        Assert.NotNull(teacherEarnings);
        Assert.True(teacherEarnings.CommissionPolicyConfigured);
        Assert.Equal(4000.00m, teacherEarnings.VerifiedTuitionGmv);
        Assert.Equal(800.00m, teacherEarnings.RecordedCommissionAmount);
        Assert.Equal(3200.00m, teacherEarnings.EligibleUnheldNetEarnings);

        // Admin records a manual payout instruction of 1500 LKR (MVP-13-011) -> visible in MVP-07-011
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/v1/admin/payouts",
            new CreateManualPayoutRequest(teacherId, 1500m, "LKR", "BOC-REF-77", "Interim settlement", "payout-idem-1"))).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var teacherPayouts = await client.GetFromJsonAsync<PaymentsPagedResult<TeacherPayoutHistoryItemDto>>("/api/v1/teacher/me/payouts");
        var payoutItem = Assert.Single(teacherPayouts!.Items);
        Assert.Equal(1500.00m, payoutItem.Amount);
        Assert.Equal("InstructionRecorded", payoutItem.Status);
        Assert.Equal("BOC-REF-77", payoutItem.BankReference);

        // MVP-07-012 & MVP-07-013: Admin Finance Summary (GMV vs Revenue) & Ledger
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var summaryBeforeRefund = await client.GetFromJsonAsync<AdminFinanceSummaryResponse>("/api/v1/admin/finance/summary");
        Assert.Equal(4000.00m, summaryBeforeRefund!.GrossMerchandiseVolumeGmv);
        Assert.Equal(800.00m, summaryBeforeRefund.RecognizedPlatformCommissionRevenue);
        Assert.NotEqual(summaryBeforeRefund.GrossMerchandiseVolumeGmv, summaryBeforeRefund.RecognizedPlatformCommissionRevenue);

        var ledgerPage = await client.GetFromJsonAsync<AdminFinanceLedgerPageResponse>("/api/v1/admin/finance/ledger");
        Assert.True(ledgerPage!.IsBalanced);
        Assert.Equal(5, ledgerPage.TotalCount);

        // MVP-07-008 & MVP-07-009: Student manual refund request + ownership + partial rejection + duplicate rejection
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student2Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/refunds",
            new CreateStudentRefundRequest(initDto.PaymentId, "Trying to refund someone else's payment"))).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student1Token);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await client.PostAsJsonAsync("/api/v1/refunds",
            new CreateStudentRefundRequest(initDto.PaymentId, "Partial refund attempt", Amount: 2000m))).StatusCode);

        var refundReqResp = await client.PostAsJsonAsync("/api/v1/refunds",
            new CreateStudentRefundRequest(initDto.PaymentId, "Schedule conflict prevented attendance"));
        Assert.Equal(HttpStatusCode.Created, refundReqResp.StatusCode);
        var studentRefund = await refundReqResp.Content.ReadFromJsonAsync<StudentRefundItemResponse>();
        Assert.Equal("Requested", studentRefund!.Status);
        Assert.Equal(4000.00m, studentRefund.Amount);

        // Duplicate refund request rejected (409)
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/v1/refunds",
            new CreateStudentRefundRequest(initDto.PaymentId, "Duplicate refund request"))).StatusCode);

        var myRefunds = await client.GetFromJsonAsync<PaymentsPagedResult<StudentRefundItemResponse>>("/api/v1/students/me/refunds");
        Assert.Single(myRefunds!.Items);

        // Admin approves & completes manual refund -> revokes enrollment, voids unpaid TeacherEarning, posts balanced reversal
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/admin/refunds/{studentRefund.RefundId}/decision",
            new RefundDecisionRequest("Approve", "Approved full manual refund"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/admin/refunds/{studentRefund.RefundId}/record-completion",
            new RecordRefundCompletionRequest("BANK-RF-900", 4000.00m, "LKR", host.Clock.GetUtcNow(), "Manual bank transfer settled"))).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", student1Token);
        var afterRefundStatus = await client.GetFromJsonAsync<PaymentStatusResponse>($"/api/v1/payments/{initDto.PaymentId}/status");
        Assert.Equal("Refunded", afterRefundStatus!.PaymentStatus);
        Assert.False(afterRefundStatus.EnrollmentActive);
    }

    [Fact]
    public async Task Concurrent_last_seat_reservation_expiry_late_payment_reconciliation_and_chargeback_preserve_invariants()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigurePayHereSandbox(
            commissionApproved: false, // Also verify unconfigured OD-03 policy does NOT manufacture zero commission!
            reservationMinutes: 10));
        using var client1 = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var client2 = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var anonClient = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        // Capacity = 1 (single seat batch!)
        var (_, adminToken, _, teacherToken, batchId, _) =
            await SeedPublishedBatchAndPricingAsync(host, client1, capacity: 1, hourlyRate: 1500m, commissionPct: 15m);

        var s1Token = await RegisterStudentAndLoginAsync(client1, host, "race1@example.test");
        var s2Token = await RegisterStudentAndLoginAsync(client2, host, "race2@example.test");

        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s1Token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s2Token);

        // Concurrent race for the single seat: exactly ONE wins (201), ONE gets 409 Conflict
        var raceTasks = await Task.WhenAll(
            client1.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "race-s1")),
            client2.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "race-s2")));

        Assert.Single(raceTasks, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(raceTasks, r => r.StatusCode == HttpStatusCode.Conflict);

        var winnerIdx = raceTasks[0].StatusCode == HttpStatusCode.Created ? 0 : 1;
        var winnerOrder = await raceTasks[winnerIdx].Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
        var loserClient = winnerIdx == 0 ? client2 : client1;
        var winnerClient = winnerIdx == 0 ? client1 : client2;

        // Advance clock 11 minutes -> winner's 10m seat hold expires!
        host.Clock.Advance(TimeSpan.FromMinutes(11));

        // Initiating payment on expired order fails with 409
        Assert.Equal(HttpStatusCode.Conflict,
            (await winnerClient.PostAsync($"/api/v1/payments/{winnerOrder!.OrderId}/initiate", null)).StatusCode);

        // Loser can now reserve the released seat and complete valid payment!
        var newOrderResp = await loserClient.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "after-expiry"));
        Assert.Equal(HttpStatusCode.Created, newOrderResp.StatusCode);
        var loserOrder = await newOrderResp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();

        Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(loserOrder!.OrderId, "PH-LOSER-PAID", "6000.00", "LKR", 2))).StatusCode);

        // LATE SUCCESS: Winner's delayed PayHere payment (6000.00 LKR) arrives AFTER seat expired AND batch is now full (1/1)!
        // Must NOT overbook batch, must record ReconciliationRequired + suspense liability + alert Admin!
        var lateWh = await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(winnerOrder.OrderId, "PH-LATE-SUCCESS", "6000.00", "LKR", 2));
        Assert.Equal(HttpStatusCode.OK, lateWh.StatusCode);
        var lateAck = await lateWh.Content.ReadFromJsonAsync<PaymentWebhookAckResponse>();
        Assert.Equal("ReconciliationRequired", lateAck!.OrderStatus);

        var lateStatus = await winnerClient.GetFromJsonAsync<PaymentStatusResponse>($"/api/v1/payments/{lateAck.PaymentId}/status");
        Assert.True(lateStatus!.ReconciliationRequired);
        Assert.False(lateStatus.EnrollmentActive);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            // Batch capacity (1) was NEVER overbooked
            Assert.Equal(1, await db.Enrollments.CountAsync(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active));
            // Admin notification was emitted for ReconciliationRequired
            Assert.True(await db.Notifications.AnyAsync(n => n.Type == "PaymentReconciliationRequired" && n.RelatedEntityId == winnerOrder.OrderId));
        }

        // Verify unconfigured OD-03 policy does NOT manufacture zero commission/earnings on teacher or admin endpoints
        using var adminClient = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var unconfiguredTeacher = await adminClient.GetFromJsonAsync<TeacherEarningsSummaryResponse>("/api/v1/teacher/me/earnings");
        Assert.False(unconfiguredTeacher!.CommissionPolicyConfigured);
        Assert.Null(unconfiguredTeacher.ConfiguredCommissionPercentage);
        Assert.Null(unconfiguredTeacher.RecordedCommissionAmount);
        Assert.Equal(6000.00m, unconfiguredTeacher.VerifiedTuitionGmv);

        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        var finSummary = await adminClient.GetFromJsonAsync<AdminFinanceSummaryResponse>("/api/v1/admin/finance/summary");
        Assert.False(finSummary!.CommissionPolicyConfigured);
        Assert.Null(finSummary.RecognizedPlatformCommissionRevenue);
        Assert.Equal(6000.00m, finSummary.GrossMerchandiseVolumeGmv);
        Assert.Equal(1, finSummary.ReconciliationRequiredCount);
        Assert.Equal(6000.00m, finSummary.UnallocatedReconciliationLiability);

        // Chargeback (-3) on loserOrder revokes active enrollment and appends linked reversing ledger rows without editing history
        var cbResp = await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(loserOrder.OrderId, "PH-LOSER-PAID", "6000.00", "LKR", -3));
        Assert.Equal(HttpStatusCode.OK, cbResp.StatusCode);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(0, await db.Enrollments.CountAsync(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active));
            var cbEntries = await db.FinancialLedgerEntries.Where(l => l.SourceType == "Chargeback").ToListAsync();
            Assert.Equal(2, cbEntries.Count);
            Assert.All(cbEntries, l => Assert.NotNull(l.RelatedTransactionGroupId));
            var allLedger = await db.FinancialLedgerEntries.ToListAsync();
            Assert.Equal(allLedger.Sum(l => l.DebitAmount), allLedger.Sum(l => l.CreditAmount));
        }
    }

    [Fact]
    public async Task Failed_and_cancelled_notifications_never_grant_access_and_cancellation_releases_seat_immediately()
    {
        using var host = new AuthFlowTests.AuthHost(customizeServices: ConfigurePayHereSandbox());
        using var client1 = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var client2 = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var anonClient = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var (_, _, _, _, batchId, _) = await SeedPublishedBatchAndPricingAsync(host, client1, capacity: 1, hourlyRate: 1000m);
        var s1Token = await RegisterStudentAndLoginAsync(client1, host, "cancel1@example.test");
        var s2Token = await RegisterStudentAndLoginAsync(client2, host, "cancel2@example.test");

        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s1Token);
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", s2Token);

        var ord1Resp = await client1.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "c1-req"));
        Assert.Equal(HttpStatusCode.Created, ord1Resp.StatusCode);
        var ord1 = await ord1Resp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();

        // Failed (-2) -> does not activate enrollment; seat remains held while unexpired
        Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(ord1!.OrderId, "PH-FAIL-1", "4000.00", "LKR", -2))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await client2.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId))).StatusCode);

        // Cancelled (-1) -> marks order Cancelled and releases seat immediately so student 2 can reserve!
        Assert.Equal(HttpStatusCode.OK, (await anonClient.PostAsync("/api/v1/payments/gateway/webhook",
            CreateSignedWebhookForm(ord1.OrderId, "PH-CANCEL-1", "4000.00", "LKR", -1))).StatusCode);

        var ord2Resp = await client2.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "c2-req"));
        Assert.Equal(HttpStatusCode.Created, ord2Resp.StatusCode);
    }

    [Fact]
    public async Task Local_payment_simulation_is_disabled_by_default_and_gated_by_environment_and_local_database()
    {
        // 1. Disabled by default -> LocalSimulationAvailable=false, POST /simulate returns 404
        using (var defaultHost = new AuthFlowTests.AuthHost(customizeServices: ConfigurePayHereSandbox()))
        {
            using var client = defaultHost.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var (_, _, _, _, batchId, _) = await SeedPublishedBatchAndPricingAsync(defaultHost, client, capacity: 2, hourlyRate: 1000m);
            var token = await RegisterStudentAndLoginAsync(client, defaultHost, "sim-default@example.test");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var ordResp = await client.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "sim-def"));
            Assert.Equal(HttpStatusCode.Created, ordResp.StatusCode);
            var ord = await ordResp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
            Assert.False(ord!.LocalSimulationAvailable);

            var simResp = await client.PostAsync($"/api/v1/payments/{ord.OrderId}/simulate", null);
            Assert.Equal(HttpStatusCode.NotFound, simResp.StatusCode);
        }

        // 2. Non-Development environment -> 404 even when Enabled=true and DB matches
        using (var stagingHost = new AuthFlowTests.AuthHost(
            customizeServices: ConfigurePayHereSandbox(),
            configureWebHost: b =>
            {
                b.UseSetting("environment", "Staging");
                b.UseSetting("Jwt:Key", "TEST_ONLY_STAGING_SIGNING_KEY_AT_LEAST_32_CHARS_LONG!");
                b.UseSetting("Jwt:Issuer", "urguru-test");
                b.UseSetting("Jwt:Audience", "urguru-test");
                b.UseSetting("Otp:Secret", "TEST_ONLY_STAGING_OTP_SECRET_DISTINCT_32_CHARS_LONG!");
                b.UseSetting("LiveKit:Url", "https://livekit.urguru.test");
                b.UseSetting("LiveKit:ApiKey", "TEST_ONLY_LIVEKIT_KEY");
                b.UseSetting("LiveKit:ApiSecret", "TEST_ONLY_LIVEKIT_SECRET_AT_LEAST_32_CHARS");
                b.UseSetting("PaymentSimulation:Enabled", "true");
                b.UseSetting("PaymentSimulation:AllowedDatabaseNames:0", "URGuru_Development");
                b.UseSetting("ConnectionStrings:SqlServer", @"Server=.\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;");
            }))
        {
            using var client = stagingHost.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var (_, _, _, _, batchId, _) = await SeedPublishedBatchAndPricingAsync(stagingHost, client, capacity: 2, hourlyRate: 1000m);
            var token = await RegisterStudentAndLoginAsync(client, stagingHost, "sim-staging@example.test");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var ord = await (await client.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "sim-stg")))
                .Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
            Assert.False(ord!.LocalSimulationAvailable);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/v1/payments/{ord.OrderId}/simulate", null)).StatusCode);
        }

        // 3. Non-local SQL Server host -> 404
        using (var remoteDbHost = new AuthFlowTests.AuthHost(
            customizeServices: ConfigurePayHereSandbox(),
            configureWebHost: b =>
            {
                b.UseSetting("PaymentSimulation:Enabled", "true");
                b.UseSetting("PaymentSimulation:AllowedDatabaseNames:0", "URGuru_Development");
                b.UseSetting("ConnectionStrings:SqlServer", "Server=prod-sql.urguru.lk;Database=URGuru_Development;Trusted_Connection=True;");
            }))
        {
            using var client = remoteDbHost.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            var (_, _, _, _, batchId, _) = await SeedPublishedBatchAndPricingAsync(remoteDbHost, client, capacity: 2, hourlyRate: 1000m);
            var token = await RegisterStudentAndLoginAsync(client, remoteDbHost, "sim-remote@example.test");
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var ord = await (await client.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "sim-rem")))
                .Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
            Assert.False(ord!.LocalSimulationAvailable);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/v1/payments/{ord.OrderId}/simulate", null)).StatusCode);
        }
    }

    [Fact]
    public async Task Local_payment_simulation_completes_enrollment_receipt_ledger_idempotently_and_enforces_ownership_and_hold()
    {
        using var host = new AuthFlowTests.AuthHost(
            customizeServices: ConfigurePayHereSandbox(reservationMinutes: 15),
            configureWebHost: b =>
            {
                b.UseSetting("PaymentSimulation:Enabled", "true");
                b.UseSetting("PaymentSimulation:AllowedDatabaseNames:0", "URGuru_Development");
                b.UseSetting("ConnectionStrings:SqlServer", @"Server=.\SQLEXPRESS;Database=URGuru_Development;Trusted_Connection=True;");
            });

        using var ownerClient = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var otherClient = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var (_, _, _, _, batchId, _) = await SeedPublishedBatchAndPricingAsync(host, ownerClient, capacity: 2, hourlyRate: 1250m);
        var ownerToken = await RegisterStudentAndLoginAsync(ownerClient, host, "sim-owner@example.test");
        var otherToken = await RegisterStudentAndLoginAsync(otherClient, host, "sim-other@example.test");

        ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
        otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);

        var ordResp = await ownerClient.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "sim-owner-req"));
        Assert.Equal(HttpStatusCode.Created, ordResp.StatusCode);
        var ord = await ordResp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
        Assert.True(ord!.LocalSimulationAvailable);

        // Other student cannot simulate owner's order -> 403 Forbidden
        var forbiddenResp = await otherClient.PostAsync($"/api/v1/payments/{ord.OrderId}/simulate", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenResp.StatusCode);

        // Owner simulates payment -> 200 OK, Paid, LocalDemoSimulator, IsSimulated=true, EnrollmentActive=true
        var simResp1 = await ownerClient.PostAsync($"/api/v1/payments/{ord.OrderId}/simulate", null);
        Assert.Equal(HttpStatusCode.OK, simResp1.StatusCode);
        var sim1 = await simResp1.Content.ReadFromJsonAsync<PaymentStatusResponse>();
        Assert.NotNull(sim1);
        Assert.Equal("Completed", sim1!.PaymentStatus);
        Assert.Equal("Paid", sim1.OrderStatus);
        Assert.Equal(PaymentService.LocalDemoProviderName, sim1.ProviderName);
        Assert.True(sim1.IsSimulated);
        Assert.True(sim1.EnrollmentActive);

        // Idempotent retry returns the same PaymentId without duplicating enrollment or ledger entries
        var simResp2 = await ownerClient.PostAsync($"/api/v1/payments/{ord.OrderId}/simulate", null);
        Assert.Equal(HttpStatusCode.OK, simResp2.StatusCode);
        var sim2 = await simResp2.Content.ReadFromJsonAsync<PaymentStatusResponse>();
        Assert.Equal(sim1.PaymentId, sim2!.PaymentId);

        // Receipt reflects IsSimulated=true and server-side demo reference
        var receipt = await ownerClient.GetFromJsonAsync<PaymentReceiptResponse>($"/api/v1/payments/{sim1.PaymentId}/receipt");
        Assert.NotNull(receipt);
        Assert.True(receipt!.IsSimulated);
        Assert.Equal(PaymentService.LocalDemoProviderName, receipt.ProviderName);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<URGuruDbContext>();
            Assert.Equal(1, await db.Enrollments.CountAsync(e => e.BatchId == batchId && e.Status == EnrollmentStatus.Active));
            var ledger = await db.FinancialLedgerEntries.ToListAsync();
            Assert.NotEmpty(ledger);
            Assert.Equal(ledger.Sum(l => l.DebitAmount), ledger.Sum(l => l.CreditAmount));
        }

        // Expired reservation -> 409 Conflict
        var ord2Resp = await otherClient.PostAsJsonAsync("/api/v1/checkout/orders", new CreateCheckoutOrderRequest(batchId, "sim-exp-req"));
        Assert.Equal(HttpStatusCode.Created, ord2Resp.StatusCode);
        var ord2 = await ord2Resp.Content.ReadFromJsonAsync<CheckoutOrderDetailResponse>();
        host.Clock.Advance(TimeSpan.FromMinutes(20));

        var expiredSimResp = await otherClient.PostAsync($"/api/v1/payments/{ord2!.OrderId}/simulate", null);
        Assert.Equal(HttpStatusCode.Conflict, expiredSimResp.StatusCode);
    }
}
