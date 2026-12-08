namespace URGuru.Api.Payments;

public sealed class CommercePolicyOptions
{
    public const string SectionName = "CommercePolicy";

    /// <summary>
    /// Duration in minutes for which a batch seat reservation remains active before expiring.
    /// </summary>
    public int SeatReservationMinutes { get; set; } = 15;

    /// <summary>
    /// False by default until OD-03 (commission rate, tax treatment, and revenue recognition base) is approved.
    /// When true, verified class payments recognize commission using the active PricingPolicy.CommissionPercentage.
    /// </summary>
    public bool CommissionPolicyApproved { get; set; } = false;

    /// <summary>
    /// False by default until OD-04 payout reserve/schedule policy is approved.
    /// When true (and CommissionPolicyApproved is true), newly calculated TeacherEarnings enter EligibleForPayout; otherwise Accrued.
    /// </summary>
    public bool EarningsImmediatelyEligibleForPayout { get; set; } = false;

    /// <summary>
    /// Optional approved direct platform fee in LKR (null when none approved under OD-03).
    /// </summary>
    public decimal? PlatformFeeAmount { get; set; }

    /// <summary>
    /// Optional approved tax percentage applied on top of tuition subtotal (null when none approved under OD-03).
    /// </summary>
    public decimal? TaxRatePercent { get; set; }

    /// <summary>
    /// Indicates whether stakeholder-approved refund/cancellation terms are configured (OD-04).
    /// </summary>
    public bool RefundPolicyApproved { get; set; } = false;

    /// <summary>
    /// Stakeholder-approved refund disclosure text shown before checkout when RefundPolicyApproved is true.
    /// </summary>
    public string? ApprovedRefundTermsText { get; set; }

    public int EffectiveReservationMinutes => Math.Clamp(SeatReservationMinutes, 1, 120);

    public string GetRefundTermsDisclosure() =>
        RefundPolicyApproved && !string.IsNullOrWhiteSpace(ApprovedRefundTermsText)
            ? ApprovedRefundTermsText.Trim()
            : "Manual full-refund requests require Finance/Operations review and external settlement; formal refund window and partial-refund terms remain pending approval (OD-04).";
}

public sealed class PaymentSimulationOptions
{
    public const string SectionName = "PaymentSimulation";

    /// <summary>
    /// Disabled by default. Must be explicitly enabled in Development alongside a local SQL Server database allowlist match.
    /// </summary>
    public bool Enabled { get; set; } = false;

    /// <summary>
    /// Exact local database names permitted for Development-only checkout payment simulation.
    /// </summary>
    public string[] AllowedDatabaseNames { get; set; } = [];
}
