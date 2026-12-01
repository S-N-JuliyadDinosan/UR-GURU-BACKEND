# Admin APIs (`MVP-13-001` through `MVP-13-012`)

> **Status:** Implemented in `URGuru.Api` (`AdminEndpoints` / `AdminService`); Second Brain contracts remain `DRAFT` pending formal product/finance sign-off.

All `/api/v1/admin/*` endpoints require `AuthorizationPolicies.AdminOnly` (authenticated active, unsuspended, email-confirmed `Admin` user) and return `Cache-Control: no-store`.

## Endpoint Mapping

| API ID | Method & Route | Request DTO | Response DTO | Status Codes | State Transitions | Audit Action | Test Coverage |
|---|---|---|---|---|---|---|---|
| `MVP-13-001` | `GET /api/v1/admin/teachers/pending` | Query: `page`, `pageSize`, `stage` | `AdminPagedResult<PendingTeacherVerificationItemDto>` | `200`, `400`, `401`, `403` | Read-only | — | `AdminEndpointsTests` |
| `MVP-13-002` | `GET /api/v1/admin/teachers/{teacherId}/verification` | Route: `teacherId` | `TeacherVerificationEvidenceResponse` | `200`, `401`, `403`, `404` | Read-only (masked NIC, protected image paths) | — | `AdminEndpointsTests` |
| `MVP-13-003` | `POST /api/v1/admin/teachers/{teacherId}/decision` | `FinalDecisionRequest` | Delegates to `TeacherFinalReviewService` | `200`, `204`, `400`, `401`, `403`, `404`, `409` | Delegates to `TeacherFinalReviewService` (`Approved`, `Rejected`, `FinalMoreInformation`, `Reopened`) | `TeacherFinalReview` | `AdminEndpointsTests` |
| `MVP-13-004` | `PATCH /api/v1/admin/teachers/{teacherId}/publication` | `SetPublicationStatusRequest` | `TeacherPublicationResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `TeacherProfile.IsPublished` (`true`/`false`) | `AdminTeacherPublished` / `AdminTeacherHidden` | `AdminEndpointsTests` |
| `MVP-13-005` | `PATCH /api/v1/admin/classes/{classId}/publication` | `SetPublicationStatusRequest` | `ClassPublicationResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `ClassOffering.Status` (`Published` / `Draft`) | `AdminClassPublished` / `AdminClassHidden` | `AdminEndpointsTests` |
| `MVP-13-006` | `GET /api/v1/admin/demos/pending` | Query: `page`, `pageSize` | `AdminPagedResult<PendingDemoItemDto>` | `200`, `400`, `401`, `403` | Read-only | — | `AdminEndpointsTests` |
| `MVP-13-007` | `POST /api/v1/admin/demos/{demoId}/decision` | `DemoDecisionRequest` | `DemoDecisionResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `Pending -> Approved` or `Rejected` | `AdminDemoApproved` / `AdminDemoRejected` | `AdminEndpointsTests` |
| `MVP-13-008` | `PATCH /api/v1/admin/batches/{batchId}/capacity` | `AdjustBatchCapacityRequest` | `BatchCapacityResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `ClassBatch.Capacity` (`1..20`, `>= confirmedSeats`) | `AdminBatchCapacityAdjusted` | `AdminEndpointsTests` |
| `MVP-13-009` | `POST /api/v1/admin/refunds/{refundId}/decision` | `RefundDecisionRequest` | `RefundResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `Requested -> Approved` or `Rejected` | `AdminRefundApproved` / `AdminRefundRejected` | `AdminEndpointsTests` |
| `MVP-13-010` | `POST /api/v1/admin/refunds/{refundId}/record-completion` | `RecordRefundCompletionRequest` | `RefundResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `Approved -> Processed` + `Payment/Order -> Refunded` + balanced ledger | `AdminRefundCompletionRecorded` | `AdminEndpointsTests` |
| `MVP-13-011` | `POST /api/v1/admin/payouts` | `CreateManualPayoutRequest` | `ManualPayoutResponse` | `201`, `200`, `400`, `401`, `403`, `404`, `409` | Creates `TeacherPayout` (`Approved` / `"InstructionRecorded"`; `ProcessedAtUtc` remains null) | `AdminPayoutInstructionRecorded` | `AdminEndpointsTests` |
| `MVP-13-012` | `PATCH /api/v1/admin/users/{userId}/status` | `ChangeUserStatusRequest` | `UserStatusResponse` | `200`, `400`, `401`, `403`, `404`, `409` | `IsActive/SuspendedAtUtc`, revokes `UserSessions`, clears `TeacherProfile.IsPublished` | `AdminUserSuspended` / `AdminUserReactivated` | `AdminEndpointsTests` |

## Conservative Choices & Unresolved Policy Gaps

1. **MVP-13-001 Pending Stages**: Includes `Submitted`, `Prechecked`, `MoreInformation`, `InterviewScheduled`, `InterviewPassed`, `InterviewFailed`, `FinalMoreInformation`, and `Reopened` with `VerificationStatus == Pending`. Excludes `Incomplete`, `Draft`, `Approved`, and `Rejected`.
2. **MVP-13-003 Decision Actions**: Delegates directly to `TeacherFinalReviewService.Decide`, supporting `Approve`, `Reject`, `MoreInformation`, and `Reopen` under existing prerequisite and self-review rules.
3. **MVP-13-004 Initial Publication State**: `TeacherProfile.IsPublished` defaults to `true` for backward compatibility with existing approved teachers and discovery tests; suspension clears `IsPublished = false`, and reactivation does not restore it automatically.
4. **MVP-13-009 / MVP-13-010 Partial Refunds & Disputes**: No partial-refund or gateway dispute policy is approved yet. `record-completion` requires `ActualAmount == Refund.Amount` and `CurrencyCode == Payment.CurrencyCode` and blocks duplicate completions via `RefundStatus` + `ExternalReference` uniqueness + ledger `SourceId` checks.
5. **MVP-13-011 Payout Completion & Commission Policy**: `POST /api/v1/admin/payouts` records an instruction (`Status = "InstructionRecorded"` / `TeacherPayoutStatus.Approved`) only against existing `EligibleForPayout` unheld `TeacherEarnings` without inventing commission rates or marking `Processed`/`PaidOut` without external bank completion.
