# MVP relationships

One coordinated context applies module configurations and cross-module FKs. M006 removes the accidental shadow FKs `ForumPostId1` and `ForumCommentId1` from `ForumReports` and binds its existing nullable target IDs to the navigation properties. Its check constraint requires exactly one target.

M007 changes forum post/comment, XACT exam/question, attempt/answer, assignment/recipient, and support case/action FKs to `Restrict` so deleting a parent cannot erase history. Other cascades remain and require a broader provider-level review. A FK alone cannot prove verified payment, enforce a 20-seat concurrent limit, or make ledger entries append-only; those need application transactions and integration tests before launch.
