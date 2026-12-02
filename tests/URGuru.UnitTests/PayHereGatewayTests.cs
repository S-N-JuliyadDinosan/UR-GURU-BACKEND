using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;
using URGuru.Integrations.Payments;
using Xunit;

namespace URGuru.UnitTests;

public sealed class PayHereGatewayTests
{
    private const string TestMerchantId = "1219999";
    private const string TestMerchantSecret = "TEST_SANDBOX_SECRET_KEY_DO_NOT_USE_IN_PROD";

    private static PayHerePaymentGateway CreateConfiguredSandboxGateway(Action<PayHereOptions>? configure = null)
    {
        var opts = new PayHereOptions
        {
            UseSandbox = true,
            AllowLiveMode = false,
            SandboxCheckoutUrl = "https://sandbox.payhere.lk/pay/checkout",
            MerchantId = TestMerchantId,
            MerchantSecret = TestMerchantSecret,
            NotifyUrl = "https://dev-webhook.example.test/api/v1/payments/gateway/webhook",
            ReturnUrl = "http://localhost:4200/student/payments?screen=PY-02",
            CancelUrl = "http://localhost:4200/student/payments?screen=PY-01&cancelled=1"
        };
        configure?.Invoke(opts);
        return new PayHerePaymentGateway(Options.Create(opts));
    }

    [Fact]
    public void FormatAmount_and_ComputeCheckoutHash_match_PayHere_specification()
    {
        Assert.Equal("1500.00", PayHerePaymentGateway.FormatAmount(1500m));
        Assert.Equal("2450.50", PayHerePaymentGateway.FormatAmount(2450.5m));

        var hash = PayHerePaymentGateway.ComputeCheckoutHash(
            merchantId: "1211149",
            orderId: "ItemNo12345",
            amount: 1000m,
            currency: "LKR",
            merchantSecret: "MzU0NTI4ODkwOTM0NTY3ODkwMTIzNDU2Nzg5MDEyMzQ=");

        Assert.Equal(32, hash.Length);
        Assert.Equal(hash.ToUpperInvariant(), hash);
    }

    [Fact]
    public void Safety_guards_reject_live_mode_without_interlock_or_non_https_notify_url()
    {
        var accidentalLive = CreateConfiguredSandboxGateway(o =>
        {
            o.UseSandbox = false;
            o.AllowLiveMode = false;
        });
        Assert.False(accidentalLive.IsConfigured);
        Assert.Contains("AllowLiveMode", accidentalLive.UnconfiguredReason);

        var mismatchedHost = CreateConfiguredSandboxGateway(o =>
        {
            o.UseSandbox = true;
            o.SandboxCheckoutUrl = "https://www.payhere.lk/pay/checkout";
        });
        Assert.False(mismatchedHost.IsConfigured);

        var insecureNotify = CreateConfiguredSandboxGateway(o =>
        {
            o.NotifyUrl = "http://localhost:5000/api/v1/payments/gateway/webhook";
        });
        Assert.False(insecureNotify.IsConfigured);
    }

    [Fact]
    public void CreateHostedCheckoutSession_signs_fields_and_never_exposes_merchant_secret()
    {
        var gateway = CreateConfiguredSandboxGateway();
        var session = gateway.CreateHostedCheckoutSession(new PaymentInitiationRequest(
            OrderId: "ord-001",
            Amount: 4500m,
            Currency: "LKR",
            ItemTitle: "Grade 13 Biology Batch A",
            CustomerFirstName: "Nimal",
            CustomerLastName: "Perera",
            CustomerEmail: "nimal@example.test",
            CustomerPhone: "0771234567",
            CustomerAddress: "Royal College",
            CustomerCity: "Colombo",
            CustomerCountry: "Sri Lanka",
            CustomField1: "pay-001"));

        Assert.True(session.Succeeded);
        Assert.True(session.IsSandbox);
        Assert.Equal("https://sandbox.payhere.lk/pay/checkout", session.CheckoutUrl);
        Assert.NotNull(session.FormFields);
        Assert.Equal("4500.00", session.FormFields!["amount"]);
        Assert.Equal("LKR", session.FormFields["currency"]);
        Assert.Equal(TestMerchantId, session.FormFields["merchant_id"]);
        Assert.False(session.FormFields.ContainsKey("merchant_secret"));
        Assert.DoesNotContain(session.FormFields.Values, v => v.Contains(TestMerchantSecret, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("2", PaymentNotificationOutcome.Success)]
    [InlineData("0", PaymentNotificationOutcome.Pending)]
    [InlineData("-1", PaymentNotificationOutcome.Cancelled)]
    [InlineData("-2", PaymentNotificationOutcome.Failed)]
    [InlineData("-3", PaymentNotificationOutcome.Chargedback)]
    public void VerifyAndParseNotification_accepts_authentic_signatures_and_rejects_tampering(
        string statusCode,
        PaymentNotificationOutcome expectedOutcome)
    {
        var gateway = CreateConfiguredSandboxGateway();
        var sig = PayHerePaymentGateway.ComputeNotificationSignature(
            TestMerchantId, "order-abc", "3200.00", "LKR", statusCode, TestMerchantSecret);

        var validFields = new Dictionary<string, string>
        {
            ["merchant_id"] = TestMerchantId,
            ["order_id"] = "order-abc",
            ["payment_id"] = "3200998877",
            ["payhere_amount"] = "3200.00",
            ["payhere_currency"] = "LKR",
            ["status_code"] = statusCode,
            ["md5sig"] = sig.ToLowerInvariant(), // verify case-insensitive hex handling
            ["method"] = "VISA",
            ["status_message"] = "Processed"
        };

        var verified = gateway.VerifyAndParseNotification(validFields);
        Assert.True(verified.IsAuthentic);
        Assert.NotNull(verified.Payload);
        Assert.Equal(expectedOutcome, verified.Payload!.Outcome);
        Assert.Equal(3200.00m, verified.Payload.Amount);

        // Tamper amount -> signature invalid
        var tamperedAmount = new Dictionary<string, string>(validFields) { ["payhere_amount"] = "100.00" };
        Assert.False(gateway.VerifyAndParseNotification(tamperedAmount).IsAuthentic);

        // Wrong merchant_id signed with attacker secret -> rejected
        var wrongMerchantSig = PayHerePaymentGateway.ComputeNotificationSignature(
            "9999999", "order-abc", "3200.00", "LKR", statusCode, TestMerchantSecret);
        var wrongMerchant = new Dictionary<string, string>(validFields)
        {
            ["merchant_id"] = "9999999",
            ["md5sig"] = wrongMerchantSig
        };
        Assert.False(gateway.VerifyAndParseNotification(wrongMerchant).IsAuthentic);
    }
}
