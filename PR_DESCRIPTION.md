
bash

cat << 'MARKDOWN'
# PR Description

## Summary of Changes

This PR implements all five assessment task areas against the existing banking platform codebase.

### Task 1 — Database Operations
- Added `BankAccounts.DailyTransferLimit` column (`NUMERIC NOT NULL DEFAULT 5000`) via EF Core migration `DailyTransferLimitMigration` and companion SQL script `002_add_daily_transfer_limit_and_transaction_index.sql`
- Added composite index `IX_AccountTransactions_BankAccountId_CreatedUtc` — covers the primary transaction listing access pattern (WHERE + ORDER BY without a table scan)
- Added composite index `IX_BankAccounts_IsActive_CreatedUtc` — covers active account listing ordered by recency
- Added unique index on `AccountNumber` — enforces business constraint at the DB level
- Updated `BankAccount` model, `BankAccountResponse`, `CreateBankAccountRequest`, and `UpdateBankAccountRequest` DTOs to include `DailyTransferLimit`
- Strengthened EF Core constraints: `HasPrecision(18,2)` on all money columns, `HasMaxLength` on all string columns
- Expanded seed data: 5 accounts covering active high-volume, active savings, dormant inactive, foreign currency, and low-balance escrow scenarios — with balance-consistent transaction history

**Why this approach scales:** The composite index `(BankAccountId, CreatedUtc)` resolves the transaction listing query (`WHERE BankAccountId = ? ORDER BY CreatedUtc DESC`) via a single index range scan rather than a full table scan + sort. At 1M+ transactions, this is the difference between O(log n) and O(n). The `(IsActive, CreatedUtc)` index similarly avoids a full scan for the account listing. All queries use `AsNoTracking()` and project directly into DTOs to avoid materialising tracked entity graphs.

---

### Task 2 — API Development
- All endpoints return correct HTTP status codes and `ProblemDetails`-compatible responses
- `PATCH /api/accounts/{id}/status` returns `204 NoContent` with optional audit `Reason` field
- Strengthened input validation: account number regex (6–20 digits), `AccountType` allowlist, `Amount` range, `Reference` character allowlist
- **Idempotency:** `Idempotency-Key` header accepted on `POST /api/accounts/{id}/transactions`
  - Persisted in `IdempotencyRecords` table (24-hour TTL)
  - Same key + same payload → returns cached 201 response without re-executing
  - Same key + different payload → 409 Conflict
  - Key > 128 chars → 400 before any business logic
  - Keys expire after 24 hours; expired keys are treated as new
- **Transaction safeguards:** insufficient funds (400), inactive account guard (400), duplicate reference detection (409)
- **Audit:** `CreatedBy` field set from authenticated username on every transaction
- **Pagination:** `GET /transactions` supports `?page=1&pageSize=50` clamped to max 200
- **Daily limit enforcement:** debit transactions rejected if today's UTC debit sum would exceed `DailyTransferLimit`

---

### Task 2.1 — Ledger Reconciliation
- `POST /api/reconciliation/run` (Admin only) runs a full ledger consistency check
- Single `GroupJoin` query compares stored `Balance` against transaction history per account
- Returns `runAt`, counts, and per-account mismatch detail for operational triage
- **Assumptions:**
  - All transactions are considered final (no pending state)
  - No windowed cutoff — all committed rows included at time of execution
  - Rounding: `NUMERIC(18,2)` in DB, `decimal` in C# — no floating-point arithmetic
  - Idempotent: re-running always produces a fresh, non-mutating result

---

### Task 3 — System Integration
- **Resilience:** Retry on 5xx with linear backoff (`250ms × attempt`); explicit 429 handling with configurable `RateLimitDelayMilliseconds`; per-request timeout via `CancellationTokenSource` linked to the caller's cancellation token
- **Caching:** Deterministic versioned key `external:posts:v1`; TTL driven by `CacheOptions.ExternalPostsTtlSeconds`; account list keys include normalised search term and page params; cache busted on every write
- **Observability:** `AddHttpLogging` (method, path, status, duration); JWT auth failure events logged; all account/transaction mutations log `AccountId`, `Amount`, `Reference`, `User`; reconciliation mismatches logged at `Warning`
- **Environment config:** Dev vs non-dev TTLs, JWT expiry, and DB path are all environment-specific via `appsettings.Development.json`

---

### Task 4 — Security, Authentication, and Authorization
- **AES hardening:** New wire format `[1B versionLen][version][12B nonce][16B GCM tag][ciphertext]`; GCM tag provides tamper detection; multi-key map supports backward-compatible decryption across key versions; unknown key version → generic error (fail closed)
- **Key strategy:** Dev keys in `appsettings.json` (acceptable); production keys injected via `Encryption__Keys__v1=<base64>` environment variable or secret manager (Azure Key Vault / AWS Secrets Manager / HashiCorp Vault)
- **JWT:** `ClockSkew = TimeSpan.Zero` — tokens expire exactly at `ExpirationMinutes`
- **RBAC fixes:** `CryptoController` elevated to `ManagerOrAdmin` (was unauthenticated); `ReconciliationController` is `AdminOnly`
- **Abuse handling:** idempotency key reuse logged at Warning; duplicate references logged at Warning; oversized keys rejected before DB access

---

### Task 5 — Tests
| Class | Count | Covers |
|-------|-------|--------|
| `AesEncryptionServiceTests` | 16 | Round-trip, nonce uniqueness, version prefix, backward-compat, tampered ciphertext/nonce/tag, unknown key, malformed base64, truncated payload, wrong key, empty input, config validation, base64 prod key, legacy fallback |
| `AuthAuthorizationTests` | 20 | Login success/fail/unknown/empty; no-token 401 on all routes; Admin/Manager/Analyst RBAC; Crypto RBAC; reconciliation RBAC; tampered/garbage JWT |
| `AccountValidationTests` | 15 | Missing fields, invalid account number/type, duplicate number, DailyTransferLimit persisted, PatchStatus flow, inactive account block, insufficient funds, duplicate reference, invalid amount, pagination, daily limit enforcement, credit bypass |
| `IdempotencyTests` | 6 | Cached response on retry, no double-post (balance check), same-key+different-payload 409, oversized key 400, no key executes normally, distinct keys independent |
| `ReconciliationTests` | 5 | Zero mismatches on clean seed, corrupted balance detected, zero-transaction account safe, response shape, idempotency of runs |
| `ExternalApiCacheTests` | 4 | Manager 200, unauthenticated 401, analyst 403, consistent cached response |

---

## How to Run and Test

```bash
# Restore and build
dotnet restore
dotnet build

# Run the API (DB is auto-created and seeded on first run)
dotnet run --project BackendAssessment

# Run all tests
dotnet test BackendAssessment.Tests

# Run a specific test class
dotnet test --filter "FullyQualifiedName~IdempotencyTests"
```

**Seeded credentials:**
| Username | Password | Role |
|---------|---------|------|
| admin | Admin123! | Admin |
| manager | Manager123! | Manager |
| analyst | Analyst123! | User |

**Get a token and call an endpoint:**
```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"manager","password":"Manager123!"}' | jq -r .data.accessToken)

curl -H "Authorization: Bearer $TOKEN" http://localhost:5000/api/accounts
```

**Idempotent transaction:**
```bash
curl -X POST http://localhost:5000/api/accounts/1/transactions \
  -H "Authorization: Bearer $TOKEN" \
  -H "Idempotency-Key: $(uuidgen)" \
  -H "Content-Type: application/json" \
  -d '{"transactionType":"Credit","amount":500,"description":"Test","reference":"TXN-001"}'
```

---

## Risks and Trade-offs

| Decision | Rationale | Trade-off |
|---------|---------|----------|
| SQLite | Matches existing setup | Not suitable for concurrent production write load; swap for PostgreSQL/SQL Server |
| MemoryCache | Simple, no extra infra | Not distributed; cache is per-process — use Redis in multi-instance deployments |
| Synchronous reconciliation | Suitable for low-frequency manual trigger | At high account counts move to a background `IHostedService` |
| No token refresh | Out of scope | Clients re-authenticate every 60 min; add refresh token endpoint for production |
| Daily limit computed at request time | No extra table required | Adds a `SUM` query per debit; consider a daily-debit ledger table at high volume |
| Cache invalidation via known key patterns | MemoryCache has no prefix-remove | In Redis use cache tags or key-set scan |
| Idempotency records not auto-purged | Kept simple | Add a scheduled `IHostedService` to delete rows where `ExpiresUtc < UtcNow` |
MARKDOWN
Output

# PR Description

## Summary of Changes

This PR implements all five assessment task areas against the existing banking platform codebase.

### Task 1 — Database Operations
- Added `BankAccounts.DailyTransferLimit` column (`NUMERIC NOT NULL DEFAULT 5000`) via EF Core migration `DailyTransferLimitMigration` and companion SQL script `002_add_daily_transfer_limit_and_transaction_index.sql`
- Added composite index `IX_AccountTransactions_BankAccountId_CreatedUtc` — covers the primary transaction listing access pattern (WHERE + ORDER BY without a table scan)
- Added composite index `IX_BankAccounts_IsActive_CreatedUtc` — covers active account listing ordered by recency
- Added unique index on `AccountNumber` — enforces business constraint at the DB level
- Updated `BankAccount` model, `BankAccountResponse`, `CreateBankAccountRequest`, and `UpdateBankAccountRequest` DTOs to include `DailyTransferLimit`
- Strengthened EF Core constraints: `HasPrecision(18,2)` on all money columns, `HasMaxLength` on all string columns
- Expanded seed data: 5 accounts covering active high-volume, active savings, dormant inactive, foreign currency, and low-balance escrow scenarios — with balance-consistent transaction history

**Why this approach scales:** The composite index `(BankAccountId, CreatedUtc)` resolves the transaction listing query (`WHERE BankAccountId = ? ORDER BY CreatedUtc DESC`) via a single index range scan rather than a full table scan + sort. At 1M+ transactions, this is the difference between O(log n) and O(n). The `(IsActive, CreatedUtc)` index similarly avoids a full scan for the account listing. All queries use `AsNoTracking()` and project directly into DTOs to avoid materialising tracked entity graphs.

---

### Task 2 — API Development
- All endpoints return correct HTTP status codes and `ProblemDetails`-compatible responses
- `PATCH /api/accounts/{id}/status` returns `204 NoContent` with optional audit `Reason` field
- Strengthened input validation: account number regex (6–20 digits), `AccountType` allowlist, `Amount` range, `Reference` character allowlist
- **Idempotency:** `Idempotency-Key` header accepted on `POST /api/accounts/{id}/transactions`
  - Persisted in `IdempotencyRecords` table (24-hour TTL)
  - Same key + same payload → returns cached 201 response without re-executing
  - Same key + different payload → 409 Conflict
  - Key > 128 chars → 400 before any business logic
  - Keys expire after 24 hours; expired keys are treated as new
- **Transaction safeguards:** insufficient funds (400), inactive account guard (400), duplicate reference detection (409)
- **Audit:** `CreatedBy` field set from authenticated username on every transaction
- **Pagination:** `GET /transactions` supports `?page=1&pageSize=50` clamped to max 200
- **Daily limit enforcement:** debit transactions rejected if today's UTC debit sum would exceed `DailyTransferLimit`

---

### Task 2.1 — Ledger Reconciliation
- `POST /api/reconciliation/run` (Admin only) runs a full ledger consistency check
- Single `GroupJoin` query compares stored `Balance` against transaction history per account
- Returns `runAt`, counts, and per-account mismatch detail for operational triage
- **Assumptions:**
  - All transactions are considered final (no pending state)
  - No windowed cutoff — all committed rows included at time of execution
  - Rounding: `NUMERIC(18,2)` in DB, `decimal` in C# — no floating-point arithmetic
  - Idempotent: re-running always produces a fresh, non-mutating result

---

### Task 3 — System Integration
- **Resilience:** Retry on 5xx with linear backoff (`250ms × attempt`); explicit 429 handling with configurable `RateLimitDelayMilliseconds`; per-request timeout via `CancellationTokenSource` linked to the caller's cancellation token
- **Caching:** Deterministic versioned key `external:posts:v1`; TTL driven by `CacheOptions.ExternalPostsTtlSeconds`; account list keys include normalised search term and page params; cache busted on every write
- **Observability:** `AddHttpLogging` (method, path, status, duration); JWT auth failure events logged; all account/transaction mutations log `AccountId`, `Amount`, `Reference`, `User`; reconciliation mismatches logged at `Warning`
- **Environment config:** Dev vs non-dev TTLs, JWT expiry, and DB path are all environment-specific via `appsettings.Development.json`

---

### Task 4 — Security, Authentication, and Authorization
- **AES hardening:** New wire format `[1B versionLen][version][12B nonce][16B GCM tag][ciphertext]`; GCM tag provides tamper detection; multi-key map supports backward-compatible decryption across key versions; unknown key version → generic error (fail closed)
- **Key strategy:** Dev keys in `appsettings.json` (acceptable); production keys injected via `Encryption__Keys__v1=<base64>` environment variable or secret manager (Azure Key Vault / AWS Secrets Manager / HashiCorp Vault)
- **JWT:** `ClockSkew = TimeSpan.Zero` — tokens expire exactly at `ExpirationMinutes`
- **RBAC fixes:** `CryptoController` elevated to `ManagerOrAdmin` (was unauthenticated); `ReconciliationController` is `AdminOnly`
- **Abuse handling:** idempotency key reuse logged at Warning; duplicate references logged at Warning; oversized keys rejected before DB access

---

### Task 5 — Tests
| Class | Count | Covers |
|-------|-------|--------|
| `AesEncryptionServiceTests` | 16 | Round-trip, nonce uniqueness, version prefix, backward-compat, tampered ciphertext/nonce/tag, unknown key, malformed base64, truncated payload, wrong key, empty input, config validation, base64 prod key, legacy fallback |
| `AuthAuthorizationTests` | 20 | Login success/fail/unknown/empty; no-token 401 on all routes; Admin/Manager/Analyst RBAC; Crypto RBAC; reconciliation RBAC; tampered/garbage JWT |
| `AccountValidationTests` | 15 | Missing fields, invalid account number/type, duplicate number, DailyTransferLimit persisted, PatchStatus flow, inactive account block, insufficient funds, duplicate reference, invalid amount, pagination, daily limit enforcement, credit bypass |
| `IdempotencyTests` | 6 | Cached response on retry, no double-post (balance check), same-key+different-payload 409, oversized key 400, no key executes normally, distinct keys independent |
| `ReconciliationTests` | 5 | Zero mismatches on clean seed, corrupted balance detected, zero-transaction account safe, response shape, idempotency of runs |
| `ExternalApiCacheTests` | 4 | Manager 200, unauthenticated 401, analyst 403, consistent cached response |

---

## How to Run and Test

```bash
# Restore and build
dotnet restore
dotnet build

# Run the API (DB is auto-created and seeded on first run)
dotnet run --project BackendAssessment

# Run all tests
dotnet test BackendAssessment.Tests

# Run a specific test class
dotnet test --filter "FullyQualifiedName~IdempotencyTests"
```

**Seeded credentials:**
| Username | Password | Role |
|---------|---------|------|
| admin | Admin123! | Admin |
| manager | Manager123! | Manager |
| analyst | Analyst123! | User |

**Get a token and call an endpoint:**
```bash
TOKEN=$(curl -s -X POST http://localhost:5000/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"username":"manager","password":"Manager123!"}' | jq -r .data.accessToken)

curl -H "Authorization: Bearer $TOKEN" http://localhost:5000/api/accounts
```

**Idempotent transaction:**
```bash
curl -X POST http://localhost:5000/api/accounts/1/transactions \
  -H "Authorization: Bearer $TOKEN" \
  -H "Idempotency-Key: $(uuidgen)" \
  -H "Content-Type: application/json" \
  -d '{"transactionType":"Credit","amount":500,"description":"Test","reference":"TXN-001"}'
```

---

## Risks and Trade-offs

| Decision | Rationale | Trade-off |
|---------|---------|----------|
| SQLite | Matches existing setup | Not suitable for concurrent production write load; swap for PostgreSQL/SQL Server |
| MemoryCache | Simple, no extra infra | Not distributed; cache is per-process — use Redis in multi-instance deployments |
| Synchronous reconciliation | Suitable for low-frequency manual trigger | At high account counts move to a background `IHostedService` |
| No token refresh | Out of scope | Clients re-authenticate every 60 min; add refresh token endpoint for production |
| Daily limit computed at request time | No extra table required | Adds a `SUM` query per debit; consider a daily-debit ledger table at high volume |
| Cache invalidation via known key patterns | MemoryCache has no prefix-remove | In Redis use cache tags or key-set scan |
| Idempotency records not auto-purged | Kept simple | Add a scheduled `IHostedService` to delete rows where `ExpiresUtc < UtcNow` |