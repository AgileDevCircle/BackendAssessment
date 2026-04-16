# Backend Engineering Coding Assessment

Build, harden, and evolve this API as if it were part of a production banking platform.

## Candidate Workflow

1. Clone the repository from GitHub.
2. Create your own feature branch.
3. Implement the tasks in this file.
4. Open a pull request with your changes.
5. Include a `PR_DESCRIPTION.md` file based on `PR_DESCRIPTION_TEMPLATE.md`.

## Assessment Focus Areas

- Scalability: query efficiency, caching strategy, API design
- Security: JWT auth, RBAC, safe cryptography, config handling
- Reliability: external API resilience and observability
- Engineering quality: clean code, tests, documentation, trade-off discussion

## Seeded Accounts

Use `POST /api/auth/login` with:

- `admin / Admin123!` (Admin)
- `manager / Manager123!` (Manager)
- `analyst / Analyst123!` (User)

## Required Tasks

### 1) Database Operations

1. Add and apply migration(s) for:
   - `BankAccounts.DailyTransferLimit` (required, sensible default)
   - index on `AccountTransactions(BankAccountId, CreatedUtc)` or an improved variant
2. Update entity model, DTOs, and endpoints to support the new field.
3. Optimize account listing and transaction query paths and document why your approach scales.
4. Enforce stronger validation/constraints at both API and database levels.
5. Expand seed data for realistic banking scenarios (active, dormant, high-volume transaction accounts).

### 2) API Development

1. Ensure REST endpoints return correct status codes and problem details.
2. Confirm and improve `PATCH /api/accounts/{id}/status` behavior if needed.
3. Strengthen input validation and model binding safeguards.
4. Improve OpenAPI docs with endpoint descriptions and example payloads.
5. Implement transfer idempotency keys for money movement endpoints:
   - accept idempotency key via header or request field
   - persist and deduplicate requests safely
   - return consistent responses for retries
   - define key expiry and conflict behavior
6. Add transaction posting safeguards (insufficient funds, audit fields, and duplicate reference handling).

### 2.1) Ledger Reconciliation Scenario

1. Add a reconciliation workflow that verifies account balance consistency against transaction history.
2. Expose a reconciliation endpoint or job trigger (manual or scheduled) with clear result output.
3. Detect and report mismatches with enough detail for operational triage.
4. Document reconciliation assumptions (cutoff windows, pending transactions, rounding strategy, retry behavior).

### 3) System Integration

1. Improve external API resilience:
   - retries
   - timeout control
   - explicit handling for rate-limit responses
2. Improve caching:
   - deterministic keys
   - invalidation strategy
   - environment-driven TTL configuration
3. Add logging and basic monitoring hooks suitable for production triage.
4. Add traceability around account/transaction identifiers in logs for audit readiness.
5. Validate environment-specific configuration behavior (dev vs non-dev).

### 4) Security, Authentication, and Authorization

1. Review AES implementation and improve key management strategy.
2. Verify RBAC rules for all protected routes.
3. Improve authentication claims/expiry handling and token validation assumptions.
4. Document any identified risks and mitigations.

### 4.1) Security Awareness and Encryption Challenge (Required)

1. Produce a short threat model for account transactions and transfer flows.
2. Identify at least 5 concrete security risks in the current code or configuration and classify each by severity.
3. For each identified risk, implement a fix or document a compensating control with rationale.
4. Implement encryption hardening with all of the following:
   - key source strategy for non-development environments (for example: secret manager, env var, vault)
   - key version identifier in encrypted payload format
   - backward-compatible decryption for at least one previous key version
   - tamper detection and fail-closed behavior
5. Add abuse-case handling for money movement endpoints:
   - replay attempts (idempotency key reuse)
   - duplicate transaction references
   - suspicious input payload patterns and safe error responses
6. Add minimal security telemetry:
   - security-relevant structured logs (without leaking secrets)
   - correlation metadata for tracing suspicious activity

### 5) Testing Requirements

Add or extend automated tests covering:

- AES encryption/decryption behavior
- Authentication and authorization (RBAC)
- Validation and status code behavior
- External API + caching path
- Transfer idempotency behavior (retry returns same logical outcome)
- Ledger reconciliation checks (balanced and mismatch paths)
- Threat-path encryption tests (tampered payload, wrong key version, malformed ciphertext)
- Access-control abuse tests (privilege escalation attempts and replay attempts)

## Deliverables

- Clean commit history with meaningful messages
- Updated documentation (`README.md` if needed)
- `PR_DESCRIPTION.md` containing:
  - summary of changes
  - rationale
  - how to run and test
  - risks and trade-offs
- `SECURITY_REVIEW.md` containing:
  - threat model summary
  - identified vulnerabilities and severity
  - implemented mitigations and residual risks

## Evaluation Notes

You are not required to over-engineer. Prioritize clear decisions, correct behavior, and pragmatic trade-offs.
