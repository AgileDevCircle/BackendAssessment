using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Models;
using BackendAssessment.Options;
using BackendAssessment.Services.Interfaces;
using BackendAssessment.Shared;
using BackendAssessment.Shared.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace BackendAssessment.Services
{
    public class AccountService : IAccountService
    {
        private readonly AppDbContext _dbContext;
        private readonly IMemoryCache _memoryCache;
        private readonly CacheOptions _cacheOptions;
        private readonly IIdempotencyService _idempotencyService;
        private readonly ILogger<AccountService> _logger;

        public AccountService(AppDbContext dbContext, IMemoryCache memoryCache,
            IOptions<CacheOptions> cacheOptions, IIdempotencyService idempotencyService,
            ILogger<AccountService> logger)
        {
            _dbContext = dbContext;
            _memoryCache = memoryCache;
            _cacheOptions = cacheOptions.Value;
            _idempotencyService = idempotencyService;
            _logger = logger;
        }

        public async Task<Response<PageResponse<BankAccountResponse>>> GetAllAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 200);

            var normSearch = search?.Trim().ToLowerInvariant() ?? string.Empty;
            var cacheKey = $"accounts:list:{normSearch}:p{page}:s{pageSize}";

            if (_memoryCache.TryGetValue(cacheKey, out IReadOnlyList<BankAccountResponse>? cached)
                && cached is not null)
            {
                return Response<PageResponse<BankAccountResponse>>.Success(cached.Paginate(page));
            }

            var query = _dbContext.BankAccounts.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(normSearch))
            {
                query = query.Where(x =>
                    x.AccountNumber.Contains(normSearch) ||
                    EF.Functions.Like(x.AccountName.ToLower(), $"%{normSearch}%"));
            }

            var accounts = await query
                .OrderByDescending(x => x.CreatedUtc)
                .Select(x => new BankAccountResponse
                {
                    Id = x.Id,
                    AccountNumber = x.AccountNumber,
                    AccountName = x.AccountName,
                    AccountType = x.AccountType,
                    CurrencyCode = x.CurrencyCode,
                    Balance = x.Balance,
                    DailyTransferLimit = x.DailyTransferLimit,
                    IsActive = x.IsActive,
                    CreatedUtc = x.CreatedUtc
                })
                .PaginateAsync(page, pageSize, cancellationToken);

            _memoryCache.Set(cacheKey, (IReadOnlyList<BankAccountResponse>)accounts,
                TimeSpan.FromSeconds(_cacheOptions.AccountsTtlSeconds));

            return Response<PageResponse<BankAccountResponse>>.Success(accounts);
        }

        public async Task<Response<BankAccountResponse>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var cacheKey = $"accounts:{id}";

            if (_memoryCache.TryGetValue(cacheKey, out BankAccountResponse? cached) && cached is not null)
            {
                return Response<BankAccountResponse>.Success(cached);
            }

            var account = await _dbContext.BankAccounts.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new BankAccountResponse
                {
                    Id = x.Id,
                    AccountNumber = x.AccountNumber,
                    AccountName = x.AccountName,
                    AccountType = x.AccountType,
                    CurrencyCode = x.CurrencyCode,
                    Balance = x.Balance,
                    DailyTransferLimit = x.DailyTransferLimit,
                    IsActive = x.IsActive,
                    CreatedUtc = x.CreatedUtc
                })
                .SingleOrDefaultAsync(cancellationToken);

            if (account is null)
            {
                return Response<BankAccountResponse>.Failure("Account not found", StatusCodes.Status404NotFound);
            }

            _memoryCache.Set(cacheKey, account, TimeSpan.FromSeconds(_cacheOptions.AccountsTtlSeconds));
            return Response<BankAccountResponse>.Success(account);
        }

        public async Task<Response<PageResponse<TransactionResponse>>> GetTransactionsAsync(int id, int page, int pageSize, CancellationToken token)
        {
            page = Math.Max(1, page);
            pageSize = Math.Clamp(pageSize, 1, 200);

            var accountExists = await _dbContext.BankAccounts.AnyAsync(x => x.Id == id, token);
            if (!accountExists)
            {
                return Response<PageResponse<TransactionResponse>>.Failure("Account not found", StatusCodes.Status404NotFound);
            }

            var cacheKey = $"accounts:{id}:transactions:p{page}:s{pageSize}";
            if (_memoryCache.TryGetValue(cacheKey, out IReadOnlyList<TransactionResponse>? cached) && cached is not null)
            {
                return Response<PageResponse<TransactionResponse>>.Success(cached.Paginate(page));
            }

            var transactions = await _dbContext.AccountTransactions.AsNoTracking()
                .Where(x => x.BankAccountId == id)
                .OrderByDescending(x => x.CreatedUtc)
                .Select(x => new TransactionResponse
                {
                    Id = x.Id,
                    BankAccountId = x.BankAccountId,
                    TransactionType = x.TransactionType,
                    Amount = x.Amount,
                    Description = x.Description,
                    Reference = x.Reference,
                    CreatedBy = x.CreatedBy,
                    CreatedUtc = x.CreatedUtc
                }).PaginateAsync(page, pageSize, token);

            _memoryCache.Set(cacheKey, (IReadOnlyList<TransactionResponse>)transactions,
                TimeSpan.FromSeconds(_cacheOptions.AccountTransactionsTtlSeconds));

            return Response<PageResponse<TransactionResponse>>.Success(transactions);
        }

        public async Task<Response<BankAccountResponse>> CreateAsync(CreateBankAccountRequest request, string? createdBy, CancellationToken cancellationToken = default)
        {
            var trimmedAccountNumber = request.AccountNumber.Trim();

            if (await _dbContext.BankAccounts.AnyAsync(x => x.AccountNumber == trimmedAccountNumber, cancellationToken))
            {
                return Response<BankAccountResponse>.Failure("Account number already exists.", StatusCodes.Status409Conflict);
            }

            var account = new BankAccount
            {
                AccountNumber = trimmedAccountNumber,
                AccountName = request.AccountName.Trim(),
                AccountType = request.AccountType.Trim(),
                CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant(),
                Balance = request.OpeningBalance,
                DailyTransferLimit = request.DailyTransferLimit,
                IsActive = true,
                CreatedUtc = DateTime.UtcNow,
            };

            _dbContext.BankAccounts.Add(account);
            await _dbContext.SaveChangesAsync(cancellationToken);

            _memoryCache.Invalidate("accounts", account.Id);

            _logger.LogInformation(
                "Account created: AccountId={AccountId} AccountNumber={AccountNumber} by {User}",
                account.Id, account.AccountNumber, createdBy ?? "unknown");

            var responseDto = MapToResponse(account);

            return Response<BankAccountResponse>.Success(responseDto, StatusCodes.Status201Created);
        }

        public async Task<Response<string>> UpdateAsync(int id, UpdateBankAccountRequest request, string? updatedBy, CancellationToken cancellationToken = default)
        {
            var account = await _dbContext.BankAccounts
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (account is null)
            {
                return Response<string>.Failure("Account not found", StatusCodes.Status404NotFound);
            }

            account.AccountName = request.AccountName.Trim();
            account.AccountType = request.AccountType.Trim();
            account.CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant();
            account.DailyTransferLimit = request.DailyTransferLimit;
            account.IsActive = request.IsActive;
            account.UpdatedUtc = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);

            _memoryCache.Invalidate("accounts", account.Id);

            _logger.LogInformation("Account updated: AccountId={AccountId} by {User}", id, updatedBy ?? "unknown");
            return Response<string>.Success("Update succesful", StatusCodes.Status204NoContent);
        }


        public async Task<Response<string>> UpdateStatus(int id, PatchAccountStatusRequest request, string? userName, CancellationToken cancellationToken)
        {
            var account = await _dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (account is null)
            {
                return Response<string>.Failure("Account not found", StatusCodes.Status404NotFound);
            }

            var previousStatus = account.IsActive;
            account.IsActive = request.IsActive;
            account.UpdatedUtc = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync(cancellationToken);
            _memoryCache.Invalidate("accounts", id);

            _logger.LogInformation(
                "Account status changed: AccountId={AccountId} PreviousStatus={PreviousStatus} NewStatus={NewStatus} " +
                "Reason={Reason} by {User}",
                id, previousStatus, request.IsActive, request.Reason ?? "not specified",
                userName ?? "unknown");

            return Response<string>.Success("Update Successful", StatusCodes.Status204NoContent);

        }

        public async Task<Response<string>> DeleteAsync(int id, string? deletedBy, CancellationToken cancellationToken = default)
        {
            var account = await _dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (account is null)
            {
                return Response<string>.Failure("Account not found", StatusCodes.Status404NotFound);
            }

            _dbContext.BankAccounts.Remove(account);
            await _dbContext.SaveChangesAsync(cancellationToken);

            _memoryCache.Invalidate("accounts", id);

            _logger.LogInformation("Account deleted: AccountId={AccountId} AccountNumber={AccountNumber} by {User}",
                id, account.AccountNumber, deletedBy ?? "unknown");

            return Response<string>.Success("Operation successful", StatusCodes.Status204NoContent);
        }

        /// <summary>
        /// Creates a new transaction (Credit or Debit) for a bank account.
        /// All business logic is handled here.
        /// </summary>

        public async Task<Response<TransactionResponse>> CreateTransactionAsync(int accountId, CreateTransactionRequest request, string? createdBy, string? idempotencyKey = null,CancellationToken cancellationToken = default)
        {
            string? requestHash = null;

            // === Idempotency Check ===
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                requestHash = EncryptionHelper.ComputeRequestHash(accountId, request);

                var cached = await _idempotencyService.TryGetAsync(idempotencyKey, requestHash, cancellationToken);

                if (cached is not null)
                {
                    return Response<TransactionResponse>.FromIdempotencyResult(cached);
                }
            }

            var account = await _dbContext.BankAccounts
                .SingleOrDefaultAsync(x => x.Id == accountId, cancellationToken);

            if (account is null)
                return Response<TransactionResponse>.NotFound("Account not found");

            if (!account.IsActive)
                return Response<TransactionResponse>.BadRequest("Cannot post transactions to an inactive account.");

            var normalizedType = NormalizeTransactionType(request.TransactionType);

            // Check duplicate reference
            var refExists = await _dbContext.AccountTransactions.AnyAsync(x =>
                x.BankAccountId == accountId &&
                x.Reference == request.Reference.Trim(), cancellationToken);

            if (refExists)
            {
                _logger.LogWarning("Duplicate transaction reference: AccountId={AccountId} Reference={Reference} by {User}",
                    accountId, request.Reference, createdBy ?? "unknown");

                return Response<TransactionResponse>.Conflict(
                    $"A transaction with reference '{request.Reference}' already exists on this account.");
            }

            // Insufficient funds check
            if (normalizedType == TransactionType.Debit && account.Balance < request.Amount)
                return Response<TransactionResponse>.BadRequest("Insufficient funds for debit transaction.");

            // Daily transfer limit check for Debit
            if (normalizedType == TransactionType.Debit)
            {
                var today = DateTime.UtcNow.Date;
                var todayDebits = await _dbContext.AccountTransactions
                    .Where(x => x.BankAccountId == accountId
                             && x.TransactionType == TransactionType.Debit
                             && x.CreatedUtc >= today)
                    .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;

                if (todayDebits + request.Amount > account.DailyTransferLimit)
                {
                    _logger.LogWarning("Daily transfer limit exceeded for AccountId={AccountId}", accountId);

                    return Response<TransactionResponse>.BadRequest(
                        $"This transaction would exceed the account's daily transfer limit of {account.DailyTransferLimit:N2}.");
                }
            }

            // === 3. Process the transaction ===
            account.Balance = normalizedType == TransactionType.Credit
                ? account.Balance + request.Amount
                : account.Balance - request.Amount;

            account.UpdatedUtc = DateTime.UtcNow;

            var transaction = new AccountTransaction
            {
                BankAccountId = account.Id,
                TransactionType = normalizedType,
                Amount = request.Amount,
                Description = request.Description.Trim(),
                Reference = request.Reference.Trim(),
                CreatedBy = createdBy ?? "unknown",
                CreatedUtc = DateTime.UtcNow
            };

            _dbContext.AccountTransactions.Add(transaction);
            await _dbContext.SaveChangesAsync(cancellationToken);

            _memoryCache.Invalidate("accounts", accountId);

            _logger.LogInformation(
                "Transaction posted: AccountId={AccountId}, TransactionId={TransactionId}, Type={Type}, Amount={Amount}, Reference={Reference}",
                accountId, transaction.Id, transaction.TransactionType, transaction.Amount, transaction.Reference);

            var responseDto = new TransactionResponse
            {
                Id = transaction.Id,
                BankAccountId = transaction.BankAccountId,
                TransactionType = transaction.TransactionType,
                Amount = transaction.Amount,
                Description = transaction.Description,
                Reference = transaction.Reference,
                CreatedBy = transaction.CreatedBy,
                CreatedUtc = transaction.CreatedUtc
            };

            var result = Response<TransactionResponse>.Created(responseDto);

            // === Store idempotency record (only on successful creation) ===
            if (!string.IsNullOrWhiteSpace(idempotencyKey) && requestHash is not null)
            {
                var body = JsonSerializer.Serialize(responseDto);
                await _idempotencyService.StoreAsync(
                    idempotencyKey,
                    requestHash,
                    StatusCodes.Status201Created,
                    body,
                    cancellationToken);
            }

            return result;
        }

        private static BankAccountResponse MapToResponse(BankAccount account) => new()
        {
            Id = account.Id,
            AccountNumber = account.AccountNumber,
            AccountName = account.AccountName,
            AccountType = account.AccountType,
            CurrencyCode = account.CurrencyCode,
            Balance = account.Balance,
            DailyTransferLimit = account.DailyTransferLimit,
            IsActive = account.IsActive,
            CreatedUtc = account.CreatedUtc
        };

        private static string NormalizeTransactionType(string raw) => char.ToUpperInvariant(raw[0]) + raw[1..].ToLowerInvariant();
    }
}
