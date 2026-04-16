-- Initial schema for assessment starter
CREATE TABLE IF NOT EXISTS Users (
    Id INTEGER NOT NULL,
    Username TEXT NOT NULL,
    PasswordHash TEXT NOT NULL,
    Role TEXT NOT NULL,
    IsActive INTEGER NOT NULL DEFAULT 1,
    CreatedUtc TEXT NOT NULL,
    CONSTRAINT PK_Users PRIMARY KEY (Id)
);

CREATE UNIQUE INDEX IF NOT EXISTS IX_Users_Username ON Users(Username);

CREATE TABLE IF NOT EXISTS BankAccounts (
    Id INTEGER NOT NULL,
    AccountNumber TEXT NOT NULL,
    AccountName TEXT NOT NULL,
    AccountType TEXT NOT NULL,
    CurrencyCode TEXT NOT NULL,
    Balance NUMERIC NOT NULL,
    IsActive INTEGER NOT NULL DEFAULT 1,
    CreatedUtc TEXT NOT NULL,
    UpdatedUtc TEXT NULL,
    CONSTRAINT PK_BankAccounts PRIMARY KEY (Id)
);

CREATE UNIQUE INDEX IF NOT EXISTS IX_BankAccounts_AccountNumber ON BankAccounts(AccountNumber);
CREATE INDEX IF NOT EXISTS IX_BankAccounts_IsActive_CreatedUtc ON BankAccounts(IsActive, CreatedUtc DESC);

CREATE TABLE IF NOT EXISTS AccountTransactions (
    Id INTEGER NOT NULL,
    BankAccountId INTEGER NOT NULL,
    TransactionType TEXT NOT NULL,
    Amount NUMERIC NOT NULL,
    Description TEXT NOT NULL,
    Reference TEXT NOT NULL,
    CreatedUtc TEXT NOT NULL,
    CONSTRAINT PK_AccountTransactions PRIMARY KEY (Id),
    CONSTRAINT FK_AccountTransactions_BankAccounts_BankAccountId
        FOREIGN KEY (BankAccountId) REFERENCES BankAccounts(Id)
);

CREATE INDEX IF NOT EXISTS IX_AccountTransactions_BankAccountId_CreatedUtc
ON AccountTransactions(BankAccountId, CreatedUtc DESC);
