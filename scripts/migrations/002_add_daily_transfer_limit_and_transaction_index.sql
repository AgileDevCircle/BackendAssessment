-- Assessment task migration script
-- Candidate task: validate compatibility with your chosen DB provider and migration approach.

ALTER TABLE BankAccounts ADD DailyTransferLimit NUMERIC DEFAULT 5000 NOT NULL;

CREATE INDEX IF NOT EXISTS IX_AccountTransactions_BankAccountId_Reference
ON AccountTransactions(BankAccountId, Reference);

-- 3. Index: (IsActive, CreatedUtc) on BankAccounts
--    Supports: WHERE IsActive = ? ORDER BY CreatedUtc DESC
--    Used by: account listing with optional active-filter
CREATE INDEX IF NOT EXISTS IX_BankAccounts_IsActive_CreatedUtc
    ON BankAccounts(IsActive, CreatedUtc DESC);

-- 4. IdempotencyRecords table (new in this migration set)
CREATE TABLE IF NOT EXISTS IdempotencyRecords (
    Id               INTEGER PRIMARY KEY AUTOINCREMENT,
    IdempotencyKey   TEXT NOT NULL,
    RequestHash      TEXT NOT NULL,
    ResponseStatusCode INTEGER NOT NULL,
    ResponseBody     TEXT NOT NULL,
    CreatedUtc       TEXT NOT NULL,
    ExpiresUtc       TEXT NOT NULL
);

-- Fast key lookup (also enforces uniqueness to prevent race-condition duplicates)
CREATE UNIQUE INDEX IF NOT EXISTS IX_IdempotencyRecords_IdempotencyKey
    ON IdempotencyRecords(IdempotencyKey);

-- Supports efficient purging of expired records
CREATE INDEX IF NOT EXISTS IX_IdempotencyRecords_ExpiresUtc
    ON IdempotencyRecords(ExpiresUtc);
