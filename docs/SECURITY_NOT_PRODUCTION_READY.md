# Deployment readiness

The backend now has local login, email verification, sessions, MFA, profile and verification APIs, and encrypted local evidence storage. It has not been approved for real student or teacher data or payments.

Before deployment, configure a durable protected key store, production JWT and challenge keys, SMTP, and a private evidence volume with backup and retention. Test SQL registration and migration rollback against a disposable SQL Server database. Add API rate limits, operational monitoring, audit retention, malware scanning for uploads, and provider-backed delivery checks. Verify privacy, safeguarding, and administrative access requirements with the project owners.

The SMS verification routes IDE-011 and IDE-012 await a future SMS provider. The payment, class, and XACT features are outside the current IDE/PRO tracker slice.
