# Discovery API contract (MVP-03-001–003)

This implements BR-03, AC-05/06 and UG-RULE-008/011/012. The earlier `03-DISCOVERY` files are route scaffolds, not response contracts. These three GET routes are anonymous and have a per-IP limit of 120 requests per minute. They return JSON directly, following the existing API convention.

## Public eligibility

A teacher is public only while `VerificationStatus=Approved`, their user is active and unsuspended, and they have at least one eligible published class. The published class is the fail-closed public opt-in because `TeacherProfile` has no publication flag. A class is eligible only while `Status=Published`, grade is 12 or 13, medium is Tamil/Sinhala/English, and it has an active subject linked to an active BIO or MATHS stream. Eligibility is evaluated on every request. A missing or ineligible teacher returns 404 on both detail routes. NIC format never determines approval.

Only scheduled or ongoing batches with `EndsOn` today or later can contribute a schedule. A schedule is **available** if the next occurrence of its weekday, including today, is within its batch start/end and schedule effective bounds, and its stored zone is `Asia/Colombo`. `day` matches that next occurrence; `slot` (when supplied with `day`) matches `StartTime <= slot < EndTime`. This means a future schedule beyond the next seven days does not match until its first weekly occurrence enters the window. Schedules describe timetable availability, not unreserved seats.

`hourlyFeeLkr` is the platform hourly rate from exactly one active `PricingPolicy` satisfying `EffectiveFromUtc <= now < EffectiveToUtc` (or no end). If no policy or multiple policies qualify, it is `null`; fee-filtered searches then return an empty page. It is not a class total or a teacher-entered rate. `hasDemo` is true only when a demo is linked to that teacher and class, processing is `Ready`, moderation is `Approved`, and `PublishedAtUtc` is set. No playback URL is returned. Ratings are absent.

## Requests

`GET /api/v1/teachers` accepts these optional, single-valued parameters:

| Parameter | Meaning |
| --- | --- |
| `search` | 1–100 characters after trimming; case-insensitive SQL collation search of display name, headline or eligible published class title. |
| `subjectId` | Nonempty GUID of an active supported A/L subject. |
| `medium` | `Tamil`, `Sinhala` or `English`. |
| `minFee`, `maxFee` | Nonnegative decimal LKR hourly bounds, inclusive; minimum cannot exceed maximum. |
| `day` | Weekday name, Sunday through Saturday, case-insensitive. |
| `slot` | `HH:mm` Asia/Colombo local time; requires `day`. |
| `hasDemo` | `true` or `false`; `false` imposes no demo requirement. |
| `page`, `pageSize` | 1-based page, 1–10000; size 1–50, default 20. |
| `sort` | `name` (default) or `nameDesc`, with teacher ID as stable tie breaker. |

Subject, medium, day, slot and demo restrictions must match the same published class. `GET /api/v1/teachers/{teacherId}` takes a nonempty GUID and no query parameters. `GET /api/v1/teachers/{teacherId}/classes` takes a nonempty GUID plus `page` and `pageSize` with the same bounds. Classes sort by title then class ID. Unknown, duplicate, malformed, unsupported and unreasonable query parameters return 400 `{ "error": "..." }`. Missing/ineligible teachers return 404, including when querying their classes; rate limiting returns 429.

## Responses

Browse returns `200` with `{ "items": [TeacherSummary], "pageNumber": 1, "pageSize": 20, "totalCount": 0 }`. An empty match uses `items: []`. A summary has `id`, `displayName`, `headline`, `subjects` (`id`, `code`, `name`), `mediums`, and `classes` (all eligible public offering summaries). Detail returns `200` with `id`, `displayName`, `headline`, `biography`, and `classes`. The classes route returns the same page envelope with `PublicClass` items. Each class has `id`, `title`, `grade`, `medium`, `subjects`, `schedules` (`day`, `startTime`, `endTime`, `timeZoneId`), nullable `hourlyFeeLkr`, and `hasDemo`.

Example: `GET /api/v1/teachers?medium=Tamil&day=Monday&slot=09:00&pageSize=1` can return:

```json
{
  "items": [{
    "id": "11111111-1111-1111-1111-111111111111",
    "displayName": "Alice Tutor", "headline": "A/L science",
    "subjects": [{"id":"22222222-2222-2222-2222-222222222222","code":"CHEM","name":"Chemistry"}],
    "mediums": ["Tamil"],
    "classes": [{"id":"33333333-3333-3333-3333-333333333333","title":"Chemistry class","grade":12,"medium":"Tamil","subjects":[{"id":"22222222-2222-2222-2222-222222222222","code":"CHEM","name":"Chemistry"}],"schedules":[{"day":"Monday","startTime":"09:00:00","endTime":"10:00:00","timeZoneId":"Asia/Colombo"}],"hourlyFeeLkr":1500.00,"hasDemo":true}]
  }], "pageNumber": 1, "pageSize": 1, "totalCount": 1
}
```

The API projects public fields only. It never returns identity documents, NIC, contact fields, storage keys, review notes, moderation details, rosters, enrollments, payment or bank data. Later Admin, Classes, Pricing and Demo write APIs must persist the required statuses and policies; Discovery does not create them.
