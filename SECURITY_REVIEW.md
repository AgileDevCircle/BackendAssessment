# Security Review

## Threat Model Summary

*System:* Banking platform REST API (ASP.NET Core, SQLite, JWT auth, AES-256-GCM encryption)

*Trust boundary:* All external HTTP clients are untrusted. The database and configuration store are trusted (server-side only). The external JSON placeholder API is partially trusted (data integrity not guaranteed; availability not guaranteed).

*Assets at risk:*
- Account balances and transaction records (financial integrity)
- Personally identifiable information in account names and transaction descriptions
- JWT signing key (authentication bypass if leaked)
- AES encryption keys (confidentiality breach of encrypted payloads)
- Admin credentials (full platform compromise)

*Threat actors:*
- Unauthenticated external attacker (probing endpoints)
- Authenticated user attempting privilege escalation (analyst → manager/admin)
- Malicious insider with low-privilege credentials
- Replay/race-condition attacker targeting money movement

---

## Identified Vulnerabilities

### RISK-01 — AES Key Hardcoded in appsettings.json
*Severity:* HIGH

*Description (original code):*
appsettings.json contained "AesKey": "ABCDEF0123456789ABCDEF0123456789" as a plaintext 32-character string.
Any developer with repository access (or any system with the repo on disk) can read the key and decrypt all stored ciphertext.

*Fix implemented:*
- Introduced EncryptionOptions.Keys dictionary supporting multiple named key versions.
- appsettings.json now carries a development-only placeholder key under Encryption:Keys:v1.
- Non-development environments must inject keys via environment variables (Encryption__Keys__v1=<base64>) or a secret manager (Azure Key Vault, AWS Secrets Manager, HashiCorp Vault).
- The AesKey legacy field is retained for zero-downtime migration but documented as dev-only.

*Residual risk:* Development keys are still in source control (acceptable for non-production). CI/CD pipelines must be configured to inject production keys via environment variables and never commit them.

---

### RISK-02 — No Key Version in Encrypted Payload (No Tamper Detection)
*Severity:* HIGH

*Description (original code):*
The original AES-GCM implementation produced a payload of [nonce][ciphertext] with no version tag and no explicit authentication tag storage. While AES-GCM does compute an authentication tag, the tag was not stored in the payload making it impossible to verify on decryption. There was also no mechanism for key rotation — any rotation would make all existing ciphertext permanently unreadable.

*Fix implemented:*
- New wire format: [1B: versionLen][versionLen: keyId][12B: nonce][16B: GCM tag][n: ciphertext].
- GCM tag is explicitly stored and verified on decryption — any byte modification throws CryptographicException which is caught and translated to a generic InvalidOperationException (fail closed).
- Key version in payload allows backward-compatible decryption: add a new key, set CurrentKeyId, old payloads still decrypt under the old key until re-encrypted.
- Unknown key version in payload → generic error, no key inventory leaked.

*Residual risk:* Payload format is custom (not a standard like JWE). In a future hardening pass, consider migrating to a standard envelope format.

---

### RISK-03 — CryptoController Unauthenticated (Missing RBAC)
*Severity:* HIGH

*Description (original code):*
CryptoController had no [Authorize] attribute. Any unauthenticated HTTP client could call POST /api/crypto/encrypt and POST /api/crypto/decrypt, potentially decrypting any ciphertext extracted from the database.

*Fix implemented:*
CryptoController now requires [Authorize(Policy = "ManagerOrAdmin")]. Analyst (User role) and unauthenticated callers receive 401/403.

*Residual risk:* Manager-role users can still encrypt/decrypt. If decrypt access should be Admin-only, elevate the policy to AdminOnly.

---

### RISK-04 — No Idempotency on Money Movement (Replay / Double-Debit Risk)
*Severity:* HIGH

*Description (original code):*
POST /api/accounts/{id}/transactions had no idempotency mechanism. A network timeout causing a client retry would post the transaction twice, double-debiting the account. This is a standard risk in payment APIs.

*Fix implemented:*
- Clients supply Idempotency-Key header (UUID recommended, max 128 chars).
- First execution stores the response in IdempotencyRecords with a 24-hour TTL.
- Identical retry returns the cached response without re-executing the transaction.
- Different payload with the same key returns 409 Conflict (misuse detection).
- Concurrent duplicate requests: the unique DB index prevents double-insert; the second request detects the constraint and treats it as a benign race.

*Residual risk:* Keys without expiry are not automatically purged (no background cleanup job). For production, add a hosted service to delete rows where ExpiresUtc < UtcNow.

---

### RISK-05 — No Duplicate Reference Detection (Duplicate Transaction Risk)
*Severity:* MEDIUM

*Description (original code):*
No uniqueness check on (BankAccountId, Reference). The same reference could be posted multiple times (e.g., same file re-imported), creating phantom transactions and corrupting the balance.

*Fix implemented:*
- CreateTransaction checks for an existing (BankAccountId, Reference) pair before inserting.
- Returns 409 Conflict with a descriptive message if found.
- A unique composite index IX_AccountTransactions_BankAccountId_Reference provides a database-level safety net.
- Detected duplicates are logged at Warning level with AccountId and Reference for audit.

*Residual risk:* References are scoped per-account. The same reference string can legitimately appear on different accounts (by design).

---

### RISK-06 — JWT ClockSkew Allows Token Use After Expiry
*Severity:* MEDIUM

*Description (original code):*
TokenValidationParameters.ClockSkew defaults to 5 minutes in Microsoft's JWT library. A token with ExpirationMinutes = 60 was actually valid for 65 minutes.

*Fix implemented:*
ClockSkew = TimeSpan.Zero in Program.cs. Tokens expire at exactly ExpirationMinutes.

*Residual risk:* Legitimate clients with clock drift > 0 may experience premature token rejection. Mitigated by client-side token refresh before expiry.

---

### RISK-07 — Exception Detail Leakage via GlobalExceptionMiddleware
*Severity:* MEDIUM

*Description (original code):*
GlobalExceptionMiddleware forwarded ex.Message directly to the HTTP response body. For database exceptions, this can expose table names, column names, constraint names, and query fragments — all useful to an attacker.

*Fix implemented:*
- Response body now contains only a generic safe message per status code category.
- ex.Message and stack trace are logged server-side only, correlated via traceId.
- The traceId is included in the response so support teams can find the log entry.

*Residual risk:* traceId is visible to callers. This is intentional (support correlation) and not sensitive.

---

### RISK-08 — No Daily Transfer Limit Enforcement
*Severity:* MEDIUM

*Description (original code):*
DailyTransferLimit field was defined in the migration SQL but not present in the model, DTOs, or any business logic. Unlimited debits could be posted in a single day.

*Fix implemented:*
- DailyTransferLimit is now stored, validated ([Range(0.01, 10_000_000)]), and enforced.
- CreateTransaction sums today's UTC debits for the account and rejects if sum + amount > limit.
- Breaches logged at Warning with AccountId, limit, today's total, and requested amount.

*Residual risk:* The daily sum is computed at request time (a SUM query). Under high concurrency, two simultaneous requests could each read the same running total and both pass the check. A per-account row-level lock or a separate daily-debit ledger table would eliminate this race. Idempotency keys mitigate client-side retries.

---

## Security Telemetry

All security-relevant events emit structured log entries with the following fields:

| Event | Level | Fields |
|-------|-------|--------|
| Login success | Information | Username, Role |
| Login failure (wrong password) | Information | Username (no password) |
| Login failure (unknown user) | Information | Username |
| JWT authentication failure | Warning | Path, Error (no token contents) |
| Account status change | Information | AccountId, PreviousStatus, NewStatus, Reason, User |
| Transaction posted | Information | AccountId, TransactionId, Type, Amount, Reference, User |
| Duplicate reference detected | Warning | AccountId, Reference, User |
| Daily limit exceeded | Warning | AccountId, Limit, TodayDebits, Requested |
| Idempotency key conflict | Warning | IdempotencyKey |
| Reconciliation mismatch | Warning | AccountId, AccountNumber, StoredBalance, ComputedBalance, Discrepancy |
| Encrypt/Decrypt called | Information | User (no plaintext or ciphertext) |
| Unhandled exception | Error | ExceptionType, TraceId, Path (no stack trace in response) |

*What is never logged:* passwords, plaintext values, ciphertext values, full request bodies, JWT token contents.

---

## Implemented Mitigations Summary

| Risk | Severity | Status |
|------|---------|--------|
| AES key in source control | HIGH | Mitigated (env-var / secret store strategy documented) |
| No key versioning / tamper detection | HIGH | Fixed (versioned payload + GCM tag) |
| CryptoController unauthenticated | HIGH | Fixed (ManagerOrAdmin policy) |
| No idempotency on money movement | HIGH | Fixed (IdempotencyKey header + DB record) |
| No duplicate reference detection | MEDIUM | Fixed (409 + unique index) |
| JWT ClockSkew allows post-expiry use | MEDIUM | Fixed (ClockSkew = Zero) |
| Exception detail leakage | MEDIUM | Fixed (generic messages, server-side log only) |
| No daily transfer limit enforcement | MEDIUM | Fixed (enforced in CreateTransaction) |

---

## Residual Risks and Recommended Next Steps

1. *Token revocation:* JWTs cannot be invalidated before expiry without a token blocklist (Redis set of revoked jti claims). Recommended for admin accounts.
2. *Rate limiting on auth endpoint:* POST /api/auth/login has no brute-force protection. Add AspNetCoreRateLimit or a similar middleware.
3. *HTTPS enforcement:* currently suppressed in test environment. Ensure UseHttpsRedirection is active and HSTS is configured in production.
4. *Concurrent daily-limit race condition:* two simultaneous debits could both pass the daily-limit check. Mitigate with a pessimistic row lock (SELECT ... FOR UPDATE) or a daily-debit ledger table.
5. *Idempotency record purge:* expired records accumulate without a cleanup job. Add a scheduled IHostedService to delete rows where ExpiresUtc < UtcNow.
6. *Input sanitisation depth:* Description field accepts free text up to 200 chars. Consider filtering control characters for log injection safety.
7. *Refresh token flow:* absence of refresh tokens forces re-authentication every 60 minutes, incentivising longer-lived tokens. Implement a short-lived access token + longer-lived refresh token pattern.