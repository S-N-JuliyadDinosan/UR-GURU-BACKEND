# Teacher interviews (backend contract)

An administrator must first mark an application `Prechecked`. The HR role is seeded by migration M015 but has no public registration route. Provision HR accounts and assign the `HR` role through an authorized operator process using ASP.NET Identity; do not grant it from client input.

HR uses `GET /api/v1/hr/teacher-applications` for the queue, `GET /{teacherId}/interviews` for history, `POST /{teacherId}/interviews` to schedule or reschedule, and `POST /{teacherId}/interviews/{interviewId}/outcome` to record `Passed`, `Failed`, or `MoreInformation` with a required reason. A failed appointment email can be retried with `POST /{teacherId}/interviews/{interviewId}/retry-notification`. These routes require the HR role; the `/{teacherId}` prefix is `/api/v1/hr/teacher-applications`.

The schedule request is `{"scheduledAtUtc":"2026-12-01T09:00:00Z","meetLink":"https://meet.google.com/abc-defg-hij"}`. HR enters the link manually. Times are stored and returned in UTC. Clients should convert them for display using the `Asia/Colombo` time zone named in responses. No Calendar or Meet API is called, and calls are not recorded.

The relevant teacher can read their own interview history at `GET /api/v1/teachers/me/application/interviews`. The current Meet link appears only while its appointment is scheduled. Admins can read staff history at `GET /api/v1/admin/teacher-applications/{teacherId}/interviews`. These responses use `Cache-Control: no-store`. Staff history includes reasons and prior links; teacher history omits staff reasons and prior links.

Scheduling sends an appointment email through the configured identity email transport. If delivery fails after the appointment is saved, the API returns 503 and records `NotificationStatus=Failed`; HR can retry that same appointment without duplicating it. Production needs a configured SMTP transport. HR outcomes are manual review findings, not DRP verification or final teacher approval.
