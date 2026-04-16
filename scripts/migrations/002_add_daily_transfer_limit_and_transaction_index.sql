-- Assessment task migration script
-- Candidate task: validate compatibility with your chosen DB provider and migration approach.

ALTER TABLE BankAccounts ADD DailyTransferLimit NUMERIC DEFAULT 5000 NOT NULL;

CREATE INDEX IF NOT EXISTS IX_AccountTransactions_BankAccountId_Reference
ON AccountTransactions(BankAccountId, Reference);
