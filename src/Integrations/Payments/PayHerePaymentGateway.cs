using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using URGuru.Integrations.Abstractions;

namespace URGuru.Integrations.Payments;

public sealed class PayHerePaymentGateway(IOptions<PayHereOptions> optionsAccessor) : IPaymentGateway
{
    private static readonly string[] AllowedCurrencies = ["LKR", "USD"];

    private PayHereOptions Options => optionsAccessor.Value;

    public string ProviderName => "PayHere";

    public bool IsSandbox => Options.UseSandbox;

    public bool IsConfigured => Options.ValidateConfiguration().IsValid;

    public string? UnconfiguredReason => Options.ValidateConfiguration().Error;

    public PaymentInitiationResult CreateHostedCheckoutSession(PaymentInitiationRequest request)
    {
        var (valid, configError) = Options.ValidateConfiguration();
        if (!valid)
        {
            return new PaymentInitiationResult(false, configError, null, Options.UseSandbox, null);
        }

        if (string.IsNullOrWhiteSpace(request.OrderId))
        {
            return new PaymentInitiationResult(false, "OrderId is required.", null, Options.UseSandbox, null);
        }

        if (request.Amount <= 0m)
        {
            return new PaymentInitiationResult(false, "Order amount must be greater than zero.", null, Options.UseSandbox, null);
        }

        var currency = request.Currency?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!AllowedCurrencies.Contains(currency, StringComparer.Ordinal))
        {
            return new PaymentInitiationResult(false, $"Unsupported PayHere currency '{currency}'.", null, Options.UseSandbox, null);
        }

        var merchantId = Options.MerchantId.Trim();
        var formattedAmount = FormatAmount(request.Amount);
        var hash = ComputeCheckoutHash(merchantId, request.OrderId.Trim(), request.Amount, currency, Options.MerchantSecret);

        var checkoutUrl = Options.UseSandbox
            ? Options.SandboxCheckoutUrl.Trim()
            : Options.LiveCheckoutUrl.Trim();

        var returnUrl = AppendOrderQuery(Options.ReturnUrl.Trim(), request.OrderId.Trim());
        var cancelUrl = AppendOrderQuery(Options.CancelUrl.Trim(), request.OrderId.Trim());

        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["merchant_id"] = merchantId,
            ["return_url"] = returnUrl,
            ["cancel_url"] = cancelUrl,
            ["notify_url"] = Options.NotifyUrl.Trim(),
            ["order_id"] = request.OrderId.Trim(),
            ["items"] = Truncate(string.IsNullOrWhiteSpace(request.ItemTitle) ? "UR GURU Class Enrollment" : request.ItemTitle.Trim(), 255),
            ["currency"] = currency,
            ["amount"] = formattedAmount,
            ["first_name"] = Truncate(string.IsNullOrWhiteSpace(request.CustomerFirstName) ? "Student" : request.CustomerFirstName.Trim(), 100),
            ["last_name"] = Truncate(string.IsNullOrWhiteSpace(request.CustomerLastName) ? "Member" : request.CustomerLastName.Trim(), 100),
            ["email"] = Truncate(request.CustomerEmail?.Trim() ?? string.Empty, 150),
            ["phone"] = Truncate(string.IsNullOrWhiteSpace(request.CustomerPhone) ? "0770000000" : request.CustomerPhone.Trim(), 50),
            ["address"] = Truncate(string.IsNullOrWhiteSpace(request.CustomerAddress) ? "Sri Lanka" : request.CustomerAddress.Trim(), 200),
            ["city"] = Truncate(string.IsNullOrWhiteSpace(request.CustomerCity) ? "Colombo" : request.CustomerCity.Trim(), 100),
            ["country"] = Truncate(string.IsNullOrWhiteSpace(request.CustomerCountry) ? "Sri Lanka" : request.CustomerCountry.Trim(), 100),
            ["hash"] = hash
        };

        if (!string.IsNullOrWhiteSpace(request.CustomField1))
        {
            fields["custom_1"] = Truncate(request.CustomField1.Trim(), 100);
        }

        if (!string.IsNullOrWhiteSpace(request.CustomField2))
        {
            fields["custom_2"] = Truncate(request.CustomField2.Trim(), 100);
        }

        return new PaymentInitiationResult(
            Succeeded: true,
            Error: null,
            CheckoutUrl: checkoutUrl,
            IsSandbox: Options.UseSandbox,
            FormFields: fields);
    }

    public PaymentWebhookVerificationResult VerifyAndParseNotification(IReadOnlyDictionary<string, string> formFields)
    {
        var (valid, configError) = Options.ValidateConfiguration();
        if (!valid)
        {
            return new PaymentWebhookVerificationResult(false, configError ?? "Payment gateway is not configured.", null);
        }

        if (formFields is null || formFields.Count == 0)
        {
            return new PaymentWebhookVerificationResult(false, "Empty notification payload.", null);
        }

        var merchantId = GetField(formFields, "merchant_id");
        var orderId = GetField(formFields, "order_id");
        var paymentId = GetField(formFields, "payment_id");
        var payhereAmountRaw = GetField(formFields, "payhere_amount");
        var payhereCurrency = GetField(formFields, "payhere_currency");
        var statusCodeRaw = GetField(formFields, "status_code");
        var md5sig = GetField(formFields, "md5sig");

        if (string.IsNullOrWhiteSpace(merchantId) ||
            string.IsNullOrWhiteSpace(orderId) ||
            string.IsNullOrWhiteSpace(paymentId) ||
            string.IsNullOrWhiteSpace(payhereAmountRaw) ||
            string.IsNullOrWhiteSpace(payhereCurrency) ||
            string.IsNullOrWhiteSpace(statusCodeRaw) ||
            string.IsNullOrWhiteSpace(md5sig))
        {
            return new PaymentWebhookVerificationResult(false, "Missing required PayHere notification parameters.", null);
        }

        var configuredMerchantId = Options.MerchantId.Trim();
        if (!ConstantTimeEqualsAscii(merchantId, configuredMerchantId))
        {
            return new PaymentWebhookVerificationResult(false, "Merchant ID mismatch.", null);
        }

        var expectedSig = ComputeNotificationSignature(
            merchantId,
            orderId,
            payhereAmountRaw,
            payhereCurrency,
            statusCodeRaw,
            Options.MerchantSecret);

        var normalizedIncomingSig = md5sig.Trim().ToUpperInvariant();
        if (!ConstantTimeEqualsAscii(normalizedIncomingSig, expectedSig))
        {
            return new PaymentWebhookVerificationResult(false, "Invalid PayHere md5sig signature.", null);
        }

        if (!decimal.TryParse(
                payhereAmountRaw,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,
                out var parsedAmount) || parsedAmount <= 0m)
        {
            return new PaymentWebhookVerificationResult(false, "Invalid payhere_amount format.", null);
        }

        if (!int.TryParse(statusCodeRaw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var statusCode) ||
            statusCode is not (2 or 0 or -1 or -2 or -3))
        {
            return new PaymentWebhookVerificationResult(false, $"Unsupported PayHere status_code '{statusCodeRaw}'.", null);
        }

        var outcome = (PaymentNotificationOutcome)statusCode;
        var currencyUpper = payhereCurrency.Trim().ToUpperInvariant();
        var method = EmptyToNull(GetField(formFields, "method"));
        var statusMessage = EmptyToNull(GetField(formFields, "status_message"));
        var custom1 = EmptyToNull(GetField(formFields, "custom_1"));
        var custom2 = EmptyToNull(GetField(formFields, "custom_2"));

        var rawEventKey = $"{paymentId}:{orderId}:{statusCode}:{FormatAmount(parsedAmount)}:{currencyUpper}";
        var eventKey = rawEventKey.Length <= 96
            ? rawEventKey
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawEventKey)));

        var payload = new PaymentNotificationPayload(
            MerchantId: merchantId,
            OrderId: orderId,
            ProviderPaymentId: paymentId,
            Amount: decimal.Round(parsedAmount, 2, MidpointRounding.AwayFromZero),
            AmountRaw: payhereAmountRaw,
            Currency: currencyUpper,
            StatusCode: statusCode,
            Outcome: outcome,
            Method: TruncateNullable(method, 50),
            StatusMessage: TruncateNullable(statusMessage, 500),
            CustomField1: TruncateNullable(custom1, 100),
            CustomField2: TruncateNullable(custom2, 100),
            ProviderEventKey: eventKey);

        return new PaymentWebhookVerificationResult(true, null, payload);
    }

    public static string FormatAmount(decimal amount) =>
        decimal.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    public static string ComputeCheckoutHash(
        string merchantId,
        string orderId,
        decimal amount,
        string currency,
        string merchantSecret)
    {
        var hashedSecret = UpperMd5Hex(merchantSecret);
        var formattedAmount = FormatAmount(amount);
        var raw = string.Concat(merchantId, orderId, formattedAmount, currency.ToUpperInvariant(), hashedSecret);
        return UpperMd5Hex(raw);
    }

    public static string ComputeNotificationSignature(
        string merchantId,
        string orderId,
        string payhereAmountRaw,
        string payhereCurrency,
        string statusCodeRaw,
        string merchantSecret)
    {
        var hashedSecret = UpperMd5Hex(merchantSecret);
        var raw = string.Concat(merchantId, orderId, payhereAmountRaw, payhereCurrency, statusCodeRaw, hashedSecret);
        return UpperMd5Hex(raw);
    }

    private static string UpperMd5Hex(string input)
    {
        // PayHere Checkout API specification requires uppercase hex MD5 for both outbound hash and inbound md5sig.
        var bytes = Encoding.UTF8.GetBytes(input);
        var digest = MD5.HashData(bytes);
        return Convert.ToHexString(digest); // Convert.ToHexString returns uppercase hex in .NET
    }

    private static bool ConstantTimeEqualsAscii(string a, string b)
    {
        var left = Encoding.UTF8.GetBytes(a);
        var right = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(left, right);
    }

    private static string GetField(IReadOnlyDictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var val) ? val.Trim() : string.Empty;

    private static string? EmptyToNull(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Truncate(string input, int maxLength) =>
        input.Length <= maxLength ? input : input[..maxLength];

    private static string? TruncateNullable(string? input, int maxLength) =>
        input is null ? null : Truncate(input, maxLength);

    private static string AppendOrderQuery(string url, string orderId)
    {
        var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return $"{url}{separator}orderId={Uri.EscapeDataString(orderId)}";
    }
}
