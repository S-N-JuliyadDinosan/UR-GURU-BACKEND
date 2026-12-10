namespace URGuru.Integrations.Payments;

public sealed class PayHereOptions
{
    public const string SectionName = "PayHere";

    public const string DefaultSandboxCheckoutUrl = "https://sandbox.payhere.lk/pay/checkout";
    public const string DefaultLiveCheckoutUrl = "https://www.payhere.lk/pay/checkout";

    /// <summary>
    /// Defaults to true so local development and staging always target PayHere Sandbox unless explicitly switched.
    /// </summary>
    public bool UseSandbox { get; set; } = true;

    /// <summary>
    /// Explicit safety interlock: live mode is rejected unless BOTH UseSandbox == false AND AllowLiveMode == true.
    /// </summary>
    public bool AllowLiveMode { get; set; } = false;

    public string SandboxCheckoutUrl { get; set; } = DefaultSandboxCheckoutUrl;
    public string LiveCheckoutUrl { get; set; } = DefaultLiveCheckoutUrl;

    public string MerchantId { get; set; } = string.Empty;
    public string MerchantSecret { get; set; } = string.Empty;

    /// <summary>
    /// Publicly reachable HTTPS endpoint pointing to POST /api/v1/payments/gateway/webhook.
    /// </summary>
    public string NotifyUrl { get; set; } = string.Empty;

    /// <summary>
    /// Browser return URL (informational only; never activates enrollment without server webhook verification).
    /// </summary>
    public string ReturnUrl { get; set; } = string.Empty;

    /// <summary>
    /// Browser cancel URL when student exits hosted checkout.
    /// </summary>
    public string CancelUrl { get; set; } = string.Empty;

    public (bool IsValid, string? Error) ValidateConfiguration()
    {
        if (!UseSandbox && !AllowLiveMode)
        {
            return (false, "PayHere live mode is disabled by safety guard (UseSandbox=false requires AllowLiveMode=true).");
        }

        var targetUrl = UseSandbox ? SandboxCheckoutUrl : LiveCheckoutUrl;
        if (!Uri.TryCreate(targetUrl, UriKind.Absolute, out var checkoutUri) || checkoutUri.Scheme != Uri.UriSchemeHttps)
        {
            return (false, "PayHere checkout URL must be a valid HTTPS URI.");
        }

        if (UseSandbox && string.Equals(checkoutUri.Host, "www.payhere.lk", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "PayHere sandbox configuration cannot point to the live PayHere checkout host.");
        }

        if (!UseSandbox && string.Equals(checkoutUri.Host, "sandbox.payhere.lk", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "PayHere live configuration cannot point to the sandbox checkout host.");
        }

        if (string.IsNullOrWhiteSpace(MerchantId) || MerchantId.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "PayHere MerchantId is not configured.");
        }

        if (string.IsNullOrWhiteSpace(MerchantSecret) || MerchantSecret.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase))
        {
            return (false, "PayHere MerchantSecret is not configured.");
        }

        if (!Uri.TryCreate(NotifyUrl, UriKind.Absolute, out var notifyUri) || notifyUri.Scheme != Uri.UriSchemeHttps)
        {
            return (false, "PayHere NotifyUrl must be a publicly reachable HTTPS URI.");
        }

        if (!Uri.TryCreate(ReturnUrl, UriKind.Absolute, out var returnUri) ||
            (returnUri.Scheme != Uri.UriSchemeHttps && returnUri.Scheme != Uri.UriSchemeHttp))
        {
            return (false, "PayHere ReturnUrl must be a valid HTTP/HTTPS URI.");
        }

        if (!Uri.TryCreate(CancelUrl, UriKind.Absolute, out var cancelUri) ||
            (cancelUri.Scheme != Uri.UriSchemeHttps && cancelUri.Scheme != Uri.UriSchemeHttp))
        {
            return (false, "PayHere CancelUrl must be a valid HTTP/HTTPS URI.");
        }

        return (true, null);
    }
}
