# BackendAssessment

Starter codebase for backend candidates to clone, implement improvements, and submit via pull request.

## Goal

Evaluate practical engineering skills for building scalable, secure, enterprise-grade banking REST APIs.

## What Is Included

- ASP.NET Core API (.NET 10)
- SQLite with EF Core
- JWT authentication and RBAC authorization
- AES-GCM encryption service and endpoints
- External API integration with retry and rate-limit behavior
- In-memory caching with configurable TTL
- Structured logging, global error handling, and health endpoint
- Seeded accounts/transactions and migration exercise scripts
- Starter automated tests for encryption and auth/RBAC

## Quick Start

```powershell
dotnet restore
dotnet run --project BackendAssessment.csproj
```

Development OpenAPI endpoint:

- `https://localhost:<port>/openapi/v1.json`

## Candidate Flow

1. Clone repository
2. Create feature branch
3. Complete tasks in `ASSESSMENT.md`
4. Run tests and validate behavior
5. Submit PR with `PR_DESCRIPTION.md` and `SECURITY_REVIEW.md`

## Seed Credentials

- `admin / Admin123!` (Admin)
- `manager / Manager123!` (Manager)
- `analyst / Analyst123!` (User)

## Domain Scope

- Banking account lifecycle operations
- Transaction posting and balance updates
- Transfer idempotency key handling
- Ledger reconciliation and mismatch detection
- RBAC enforcement for account administration and transaction actions
