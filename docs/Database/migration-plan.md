# Migration plan

M001 Identity and curriculum; M002 classes, pricing, enrollment; M003 payments, media, resources; M004 live sessions and XACT; M005 assignments, notifications and operations; M006 forum report shadow-FK repair; M007 history-retaining FK changes. M001–M005 were preserved without modification.

M005 exists with designer and is represented in the snapshot chain. It creates extra `ForumPostId1` and `ForumCommentId1` columns. M006 drops them, which EF correctly flags as a possible data-loss operation. If M005 was applied and either shadow column contains data, stop and migrate that data to the intended columns after case-by-case review. Do not run M006 blindly. M007 changes FK delete behavior only.

An idempotent review script is in `mvp-migrations-review.sql`. No migration has been applied during this task. On 2026-11-23 the user verified in SSMS that `URGuru_Development` on `.\\SQLEXPRESS` has zero user tables. That implies M001–M007 have not created any application tables there, and the two M006 columns cannot contain existing application data. EF could not read the migration history from this process, so that inference is not an independent EF confirmation.

On this fresh database M006 and M007 are needed to reach the current model if preserving M001–M005 as written. M006 creates then drops two unnecessary shadow columns in the same migration chain; M007 changes foreign-key delete behavior. The generated `Up` script contains no table drops, data deletes, truncations, or raw SQL, but it does drop the two M006 columns and recreate several foreign keys. Database execution remains unverified. Review the SQL script and confirm migration history before approving execution. Second Brain physical schema and finance/XACT approval gates remain open.
