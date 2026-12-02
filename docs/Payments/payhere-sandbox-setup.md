# PayHere Sandbox & Commerce Policy Setup

This guide explains how to configure **PayHere Hosted Checkout (Sandbox mode)** and the backend **CommercePolicy** options for UR GURU (`MVP-07-001` through `MVP-07-013`).

> [!IMPORTANT]
> Local development and staging default to `PayHere:UseSandbox = true` and `PayHere:AllowLiveMode = false`.
> When PayHere credentials or a public HTTPS `NotifyUrl` are missing, payment initiation fails closed with `503 Service Unavailable`.
> Never commit real `MerchantId` or `MerchantSecret` values to source control.

---

## 1. PayHere Sandbox Registration & Domain Approval

1. Create or sign in to a **PayHere Sandbox** merchant account (`https://sandbox.payhere.lk`).
2. In the PayHere Sandbox portal, register the allowed domain/origin for your checkout requests (for example, your local tunnel domain or frontend staging domain) and obtain:
   - `Merchant ID`
   - `Merchant Secret` (associated with your registered domain/app)
3. Expose your local backend API over a **publicly reachable HTTPS URL** (for example using `ngrok` or `cloudflared`) so PayHere Sandbox servers can deliver server-to-server `notify_url` webhooks:
   - Example: `cloudflared tunnel --url https://localhost:7142` or `ngrok http 7142`
   - Set `PayHere:NotifyUrl` to `https://<your-tunnel-domain>/api/v1/payments/gateway/webhook`
4. Set `PayHere:ReturnUrl` and `PayHere:CancelUrl` to your Angular student payments routes:
   - `PayHere:ReturnUrl`: `http://localhost:4200/student/payments?status=return`
   - `PayHere:CancelUrl`: `http://localhost:4200/student/payments?status=cancel`
   > Note: `ReturnUrl` is informational only. Enrollment, seat confirmation, and ledger postings are only finalized after verified `POST /api/v1/payments/gateway/webhook` (`md5sig` + amount/currency validation).

---

## 2. Backend Configuration Keys (`dotnet user-secrets` / Environment)

### PayHere Options (`PayHere:*`)

| Key | Default | Description |
| :--- | :--- | :--- |
| `PayHere:UseSandbox` | `true` | Targets `https://sandbox.payhere.lk/pay/checkout` when `true`. |
| `PayHere:AllowLiveMode` | `false` | Safety interlock; live mode is rejected unless BOTH `UseSandbox=false` and `AllowLiveMode=true`. |
| `PayHere:SandboxCheckoutUrl` | `https://sandbox.payhere.lk/pay/checkout` | Sandbox checkout endpoint. |
| `PayHere:LiveCheckoutUrl` | `https://www.payhere.lk/pay/checkout` | Live checkout endpoint. |
| `PayHere:MerchantId` | `""` | PayHere Sandbox Merchant ID (required). |
| `PayHere:MerchantSecret` | `""` | PayHere Sandbox Merchant Secret used for MD5 `hash` & `md5sig` verification (required). |
| `PayHere:NotifyUrl` | `""` | Public HTTPS URL for `POST /api/v1/payments/gateway/webhook` (required). |
| `PayHere:ReturnUrl` | `""` | Student browser return URL (required). |
| `PayHere:CancelUrl` | `""` | Student browser cancel URL (required). |

Example using `dotnet user-secrets` from `UR-GURU-BACKEND/src/URGuru.Api`:

```powershell
dotnet user-secrets set "PayHere:UseSandbox" "true"
dotnet user-secrets set "PayHere:AllowLiveMode" "false"
dotnet user-secrets set "PayHere:MerchantId" "<your-sandbox-merchant-id>"
dotnet user-secrets set "PayHere:MerchantSecret" "<your-sandbox-merchant-secret>"
dotnet user-secrets set "PayHere:NotifyUrl" "https://<your-tunnel-domain>/api/v1/payments/gateway/webhook"
dotnet user-secrets set "PayHere:ReturnUrl" "http://localhost:4200/student/payments?status=return"
dotnet user-secrets set "PayHere:CancelUrl" "http://localhost:4200/student/payments?status=cancel"
```

---

## 3. Commerce Policy Options (`CommercePolicy:*` — OD-03 / OD-04 / OD-05)

Pending stakeholder policy approvals (`OD-03`, `OD-04`, `OD-05`) are represented explicitly by fail-safe flags so no unapproved commission rate, fee, tax, or refund rule is silently applied:

| Key | Default | Description |
| :--- | :--- | :--- |
| `CommercePolicy:SeatReservationMinutes` | `15` | Batch seat hold duration in minutes (clamped to `1..120`). |
| `CommercePolicy:CommissionPolicyApproved` | `false` | Must remain `false` until `OD-03` (commission rate, tax, and revenue base) is approved. |
| `CommercePolicy:EarningsImmediatelyEligibleForPayout` | `false` | Must remain `false` until `OD-04` payout reserve/schedule is approved. |
| `CommercePolicy:PlatformFeeAmount` | `null` | Optional approved fixed platform fee in LKR (`decimal?`). |
| `CommercePolicy:TaxRatePercent` | `null` | Optional approved tax percentage on tuition subtotal (`decimal?`). |
| `CommercePolicy:RefundPolicyApproved` | `false` | Indicates whether `OD-04` refund/cancellation terms are approved. |
| `CommercePolicy:ApprovedRefundTermsText` | `null` | Stakeholder-approved refund disclosure shown prior to checkout. |

---

## 4. End-to-End Verification Checklist

1. Apply database migrations (after reviewing migration SQL):
   `dotnet ef database update --project src/URGuru.Api/URGuru.Api.csproj`
2. Start the API and Angular web/admin apps.
3. Verify `POST /api/v1/checkout/orders` creates an order with server-calculated LKR price and seat reservation.
4. Verify `POST /api/v1/payments/{orderId}/initiate` returns the PayHere sandbox form fields (`sandbox.payhere.lk/pay/checkout`, `merchant_id`, `hash`, `notify_url`).
5. Complete a PayHere Sandbox test card checkout and confirm the `POST /api/v1/payments/gateway/webhook` call passes `md5sig` verification, activates enrollment, confirms the seat, and writes balanced `FinancialLedgerEntries`.
