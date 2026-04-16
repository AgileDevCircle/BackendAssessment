# Migration Scripts

This folder contains SQL-first migration exercises used in the assessment.

## Files

- `001_initial_schema.sql`: starter banking schema setup
- `002_add_daily_transfer_limit_and_transaction_index.sql`: migration scenario for adding account limits and transaction indexing

## Candidate Expectations

- Convert or align these scripts with your migration workflow (EF migrations, Flyway, DbUp, Liquibase, etc.).
- Ensure scripts are idempotent and safe to run in CI/CD pipelines.
- Document roll-forward and rollback strategy in your PR.
