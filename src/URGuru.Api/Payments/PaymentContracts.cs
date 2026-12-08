namespace URGuru.Api.Payments;

public sealed record CreateCheckoutOrderRequest(
    Guid BatchId,
    string? ClientRequestId = null);

public sealed record CheckoutOrderLineItemDto(
    string Description,
    decimal BillableHours,
    decimal HourlyRate,
    int TotalSessions,
    decimal LineAmount,
    string CurrencyCode);

public sealed record CheckoutOrderDetailResponse(
    Guid OrderId,
    Guid StudentId,
    Guid ClassOfferingId,
    string ClassTitle,
    int Grade,
    string Medium,
    string TeacherName,
    Guid BatchId,
    string BatchName,
    IReadOnlyList<CheckoutOrderLineItemDto> LineItems,
    decimal SubtotalAmount,
    decimal PlatformFeeAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string CurrencyCode,
    DateOnly? AccessStartsOn,
    DateOnly? AccessEndsOn,
    bool RefundPolicyApproved,
    string RefundTerms,
    Guid? SeatReservationId,
    string SeatReservationStatus,
    DateTimeOffset? ReservationExpiresAtUtc,
    long RemainingReservationSeconds,
    string Status,
    string? ReconciliationReason,
    bool ResumedExistingOrder,
    Guid? LatestPaymentId,
    string? LatestPaymentStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc,
    bool LocalSimulationAvailable = false);

public sealed record InitiatePaymentRequest(
    string? IdempotencyKey = null,
    string? CustomerPhone = null,
    string? CustomerCity = null);

public sealed record PaymentInitiationResponse(
    Guid PaymentId,
    Guid OrderId,
    string ProviderName,
    bool IsSandbox,
    string CheckoutUrl,
    string HttpMethod,
    IReadOnlyDictionary<string, string> FormFields,
    decimal Amount,
    string CurrencyCode,
    DateTimeOffset? ReservationExpiresAtUtc);

public sealed record PaymentWebhookAckResponse(
    bool Received,
    bool Duplicate,
    Guid OrderId,
    Guid PaymentId,
    string OrderStatus,
    string PaymentStatus);

public sealed record PaymentStatusResponse(
    Guid PaymentId,
    Guid OrderId,
    Guid BatchId,
    Guid ClassOfferingId,
    string ClassTitle,
    string BatchName,
    string ProviderName,
    string ProviderTransactionId,
    string? ProviderMethod,
    decimal Amount,
    string CurrencyCode,
    string PaymentStatus,
    string OrderStatus,
    bool EnrollmentActive,
    Guid? EnrollmentId,
    bool ReconciliationRequired,
    string? ReconciliationReason,
    string? StatusMessage,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? VerifiedAtUtc,
    DateTimeOffset? ReservationExpiresAtUtc,
    bool IsSimulated = false);

public sealed record StudentPaymentHistoryItemDto(
    Guid OrderId,
    Guid? PaymentId,
    Guid ClassOfferingId,
    string ClassTitle,
    Guid BatchId,
    string BatchName,
    decimal Amount,
    string CurrencyCode,
    string OrderStatus,
    string? PaymentStatus,
    string? ProviderName,
    string? ProviderTransactionId,
    bool EnrollmentActive,
    bool ReceiptAvailable,
    bool CanRequestRefund,
    string? ActiveRefundStatus,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc,
    DateTimeOffset? ReservationExpiresAtUtc);

public sealed record PaymentReceiptResponse(
    string ReceiptNumber,
    Guid PaymentId,
    Guid OrderId,
    string ProviderName,
    string ProviderTransactionId,
    string? ProviderMethod,
    string StudentName,
    string StudentEmail,
    Guid ClassOfferingId,
    string ClassTitle,
    Guid BatchId,
    string BatchName,
    DateOnly? AccessStartsOn,
    DateOnly? AccessEndsOn,
    decimal BillableHours,
    decimal HourlyRate,
    decimal SubtotalAmount,
    decimal PlatformFeeAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    string CurrencyCode,
    string PaymentStatus,
    string OrderStatus,
    DateTimeOffset PaidAtUtc,
    DateTimeOffset IssuedAtUtc,
    bool IsSimulated = false);

public sealed record CreateStudentRefundRequest(
    Guid PaymentId,
    string Reason,
    decimal? Amount = null);

public sealed record StudentRefundItemResponse(
    Guid RefundId,
    Guid OrderId,
    Guid PaymentId,
    Guid ClassOfferingId,
    string ClassTitle,
    Guid BatchId,
    string BatchName,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string Reason,
    string? ReviewReason,
    string? ExternalReference,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string ProcessingNote);

public sealed record TeacherEarningItemDto(
    Guid EarningId,
    Guid? OrderId,
    Guid BatchId,
    string ClassTitle,
    string BatchName,
    decimal EligibleCompletedHours,
    decimal GrossAmount,
    decimal CommissionAmount,
    decimal NetAmount,
    string Status,
    bool HeldByRefundOrDispute,
    DateTimeOffset CalculatedAtUtc);

public sealed record TeacherEarningsSummaryResponse(
    Guid TeacherProfileId,
    string CurrencyCode,
    bool CommissionPolicyConfigured,
    decimal? ConfiguredCommissionPercentage,
    string PolicyStatusNote,
    int ActivePaidEnrollmentsCount,
    decimal VerifiedTuitionGmv,
    decimal? RecordedGrossEarnings,
    decimal? RecordedCommissionAmount,
    decimal? AccruedNetEarnings,
    decimal? EligibleUnheldNetEarnings,
    decimal? RefundHeldNetEarnings,
    decimal PaidOutTotal,
    decimal PendingPayoutInstructionsTotal,
    decimal? AvailableForPayoutInstruction,
    IReadOnlyList<TeacherEarningItemDto> RecentEarnings);

public sealed record TeacherPayoutHistoryItemDto(
    Guid PayoutId,
    decimal Amount,
    string CurrencyCode,
    string Status,
    string? BankReference,
    string? Reason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ProcessedAtUtc);

public sealed record AdminFinanceSummaryResponse(
    string CurrencyCode,
    decimal GrossMerchandiseVolumeGmv,
    int CompletedPaymentsCount,
    decimal CompletedPaymentsTotal,
    int PendingPaymentsCount,
    int FailedOrCancelledPaymentsCount,
    int ReconciliationRequiredCount,
    decimal ReconciliationRequiredTotal,
    int ChargedbackCount,
    decimal ChargedbackTotal,
    int RequestedRefundsCount,
    decimal RequestedRefundsTotal,
    int ApprovedRefundsPendingCompletionCount,
    decimal ApprovedRefundsPendingCompletionTotal,
    int ProcessedRefundsCount,
    decimal ProcessedRefundsTotal,
    decimal NetCashCollectedAfterRefundsAndChargebacks,
    bool CommissionPolicyConfigured,
    decimal? RecognizedPlatformCommissionRevenue,
    decimal UnallocatedCustodialGmvLiability,
    decimal UnallocatedReconciliationLiability,
    string PolicyStatusNote,
    decimal AccruedTeacherEarningsNet,
    decimal EligibleUnheldTeacherEarningsNet,
    decimal RefundHeldTeacherEarningsNet,
    decimal VoidedTeacherEarningsNet,
    int RecordedPayoutInstructionsCount,
    decimal RecordedPayoutInstructionsTotal,
    int ProcessedPayoutsCount,
    decimal ProcessedPayoutsTotal);

public sealed record FinancialLedgerEntryDto(
    Guid EntryId,
    Guid TransactionGroupId,
    Guid? RelatedTransactionGroupId,
    Guid? RelatedOrderId,
    string EntryType,
    string AccountCode,
    decimal DebitAmount,
    decimal CreditAmount,
    string CurrencyCode,
    string SourceType,
    Guid SourceId,
    string? Description,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminFinanceLedgerPageResponse(
    IReadOnlyList<FinancialLedgerEntryDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    decimal TotalDebitsInFilter,
    decimal TotalCreditsInFilter,
    bool IsBalanced);

public sealed record PaymentsPagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
