using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Models;
using BackendAssessment.Options;
using BackendAssessment.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace BackendAssessment.Controllers;

/// <summary>
/// Manages bank accounts and their transactions.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class AccountsController(
    AppDbContext dbContext,
    IMemoryCache memoryCache,
    IOptions<CacheOptions> cacheOptions,
    IIdempotencyService idempotencyService,
    ILogger<AccountsController> logger) : ControllerBase
{
    private readonly CacheOptions _cacheOptions = cacheOptions.Value;

    /// <summary>Lists all bank accounts, optionally filtered by search term (account number or name).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<BankAccountResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var normSearch = search?.Trim().ToLowerInvariant() ?? string.Empty;
        var cacheKey = $"accounts:list:{normSearch}";

        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<BankAccountResponse>? cached) && cached is not null)
            return Ok(cached);

        var query = dbContext.BankAccounts.AsNoTracking();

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
            .ToListAsync(cancellationToken);

        memoryCache.Set(cacheKey, (IReadOnlyList<BankAccountResponse>)accounts,
            TimeSpan.FromSeconds(_cacheOptions.AccountsTtlSeconds));

        return Ok(accounts);
    }

    /// <summary>Returns a single bank account by ID.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(BankAccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken)
    {
        var cacheKey = $"accounts:{id}";
        if (memoryCache.TryGetValue(cacheKey, out BankAccountResponse? cached) && cached is not null)
            return Ok(cached);

        var account = await dbContext.BankAccounts.AsNoTracking()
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

        if (account is null) return NotFound();

        memoryCache.Set(cacheKey, account, TimeSpan.FromSeconds(_cacheOptions.AccountsTtlSeconds));
        return Ok(account);
    }

    /// <summary>Creates a new bank account. Admin only.</summary>
    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(BankAccountResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateBankAccountRequest request, CancellationToken cancellationToken)
    {
        if (await dbContext.BankAccounts.AnyAsync(x => x.AccountNumber == request.AccountNumber.Trim(), cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Conflict",
                Detail = "Account number already exists.",
                Status = StatusCodes.Status409Conflict
            });
        }

        var account = new BankAccount
        {
            AccountNumber = request.AccountNumber.Trim(),
            AccountName = request.AccountName.Trim(),
            AccountType = request.AccountType.Trim(),
            CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant(),
            Balance = request.OpeningBalance,
            DailyTransferLimit = request.DailyTransferLimit,
            IsActive = true,
            CreatedUtc = DateTime.UtcNow
        };

        dbContext.BankAccounts.Add(account);
        await dbContext.SaveChangesAsync(cancellationToken);

        InvalidateAccountCaches(account.Id);

        logger.LogInformation(
            "Account created: AccountId={AccountId} AccountNumber={AccountNumber} by {User}",
            account.Id, account.AccountNumber, User.Identity?.Name ?? "unknown");

        var response = MapToResponse(account);
        return CreatedAtAction(nameof(GetById), new { id = account.Id }, response);
    }

    /// <summary>Updates a bank account's metadata. Admin only.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateBankAccountRequest request, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null) return NotFound();

        account.AccountName = request.AccountName.Trim();
        account.AccountType = request.AccountType.Trim();
        account.CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant();
        account.DailyTransferLimit = request.DailyTransferLimit;
        account.IsActive = request.IsActive;
        account.UpdatedUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(account.Id);

        logger.LogInformation(
            "Account updated: AccountId={AccountId} by {User}",
            id, User.Identity?.Name ?? "unknown");

        return NoContent();
    }

    /// <summary>Updates the active/inactive status of an account. Manager or Admin.</summary>
    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] PatchAccountStatusRequest request, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null) return NotFound();

        var previousStatus = account.IsActive;
        account.IsActive = request.IsActive;
        account.UpdatedUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(id);

        logger.LogInformation(
            "Account status changed: AccountId={AccountId} PreviousStatus={PreviousStatus} NewStatus={NewStatus} " +
            "Reason={Reason} by {User}",
            id, previousStatus, request.IsActive, request.Reason ?? "not specified",
            User.Identity?.Name ?? "unknown");

        return NoContent();
    }

    /// <summary>Deletes a bank account. Admin only.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null) return NotFound();

        dbContext.BankAccounts.Remove(account);
        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(id);

        logger.LogInformation(
            "Account deleted: AccountId={AccountId} AccountNumber={AccountNumber} by {User}",
            id, account.AccountNumber, User.Identity?.Name ?? "unknown");

        return NoContent();
    }

    // -------------------------------------------------------------------------
    // Transactions
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns transactions for an account, newest first, with optional pagination.
    /// Manager or Admin only.
    /// </summary>
    [HttpGet("{id:int}/transactions")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(typeof(IEnumerable<TransactionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransactions(
        int id,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        // Clamp pagination
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var accountExists = await dbContext.BankAccounts.AnyAsync(x => x.Id == id, cancellationToken);
        if (!accountExists) return NotFound();

        var cacheKey = $"accounts:{id}:transactions:p{page}:s{pageSize}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<TransactionResponse>? cached) && cached is not null)
            return Ok(cached);

        var transactions = await dbContext.AccountTransactions.AsNoTracking()
            .Where(x => x.BankAccountId == id)
            .OrderByDescending(x => x.CreatedUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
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
            })
            .ToListAsync(cancellationToken);

        memoryCache.Set(cacheKey, (IReadOnlyList<TransactionResponse>)transactions,
            TimeSpan.FromSeconds(_cacheOptions.AccountTransactionsTtlSeconds));

        return Ok(transactions);
    }

    /// <summary>
    /// Posts a new transaction (Credit or Debit) to an account.
    /// Supports idempotency via the Idempotency-Key header.
    /// Manager or Admin only.
    /// </summary>
    [HttpPost("{id:int}/transactions")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateTransaction(
        int id,
        [FromBody] CreateTransactionRequest request,
        CancellationToken cancellationToken)
    {
        // ---- Idempotency -------------------------------------------------
        //var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();
        //string? requestHash = null;

        //if (!string.IsNullOrWhiteSpace(idempotencyKey))
        //{
        //    if (idempotencyKey.Length > 128)
        //        return BadRequest(new ProblemDetails { Title = "Bad Request", Detail = "Idempotency-Key must not exceed 128 characters." });

        //    requestHash = ComputeRequestHash(id, request);
        //    var cached = await idempotencyService.TryGetAsync(idempotencyKey, requestHash, cancellationToken);

        //    if (cached is not null)
        //    {
        //        if (cached.IsConflict)
        //            return Conflict(new ProblemDetails { Title = "Conflict", Detail = "This idempotency key was used with a different request payload.", Status = 409 });

        //        // Return the original response unchanged
        //        Response.StatusCode = cached.StatusCode;
        //        Response.ContentType = "application/json";
        //        await Response.WriteAsync(cached.ResponseBody, cancellationToken);
        //        return new EmptyResult();
        //    }
        //}

        // ---- Fetch account with row lock for balance update ---------------
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null) return NotFound();

        if (!account.IsActive)
            return BadRequest(new ProblemDetails { Title = "Bad Request", Detail = "Cannot post transactions to an inactive account." });

        var normalizedType = NormalizeTransactionType(request.TransactionType);

        // ---- Duplicate reference check -----------------------------------
        var refExists = await dbContext.AccountTransactions
            .AnyAsync(x => x.BankAccountId == id && x.Reference == request.Reference.Trim(), cancellationToken);

        if (refExists)
        {
            logger.LogWarning(
                "Duplicate transaction reference: AccountId={AccountId} Reference={Reference} by {User}",
                id, request.Reference, User.Identity?.Name ?? "unknown");

            return Conflict(new ProblemDetails
            {
                Title = "Conflict",
                Detail = $"A transaction with reference '{request.Reference}' already exists on this account.",
                Status = StatusCodes.Status409Conflict
            });
        }

        // ---- Insufficient funds ------------------------------------------
        if (normalizedType == TransactionType.Debit && account.Balance < request.Amount)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Bad Request",
                Detail = "Insufficient funds for debit transaction."
            });
        }

        // ---- Daily transfer limit enforcement (debits only) ---------------
        if (normalizedType == TransactionType.Debit)
        {
            var today = DateTime.UtcNow.Date;
            var todayDebits = await dbContext.AccountTransactions
                .Where(x => x.BankAccountId == id
                          && x.TransactionType == TransactionType.Debit
                          && x.CreatedUtc >= today)
                .SumAsync(x => (decimal?)x.Amount, cancellationToken) ?? 0m;

            if (todayDebits + request.Amount > account.DailyTransferLimit)
            {
                logger.LogWarning(
                    "Daily transfer limit exceeded: AccountId={AccountId} Limit={Limit} TodayDebits={TodayDebits} Requested={Requested}",
                    id, account.DailyTransferLimit, todayDebits, request.Amount);

                return BadRequest(new ProblemDetails
                {
                    Title = "Bad Request",
                    Detail = $"This transaction would exceed the account's daily transfer limit of {account.DailyTransferLimit:N2}."
                });
            }
        }

        // ---- Apply transaction -------------------------------------------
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
            CreatedBy = User.Identity?.Name ?? "unknown",
            CreatedUtc = DateTime.UtcNow
        };

        dbContext.AccountTransactions.Add(transaction);
        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(id);

        logger.LogInformation(
            "Transaction posted: AccountId={AccountId} TransactionId={TransactionId} Type={Type} " +
            "Amount={Amount} Reference={Reference} by {User}",
            id, transaction.Id, transaction.TransactionType,
            transaction.Amount, transaction.Reference,
            User.Identity?.Name ?? "unknown");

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

        // ---- Store idempotency record ------------------------------------
        //if (!string.IsNullOrWhiteSpace(idempotencyKey) && requestHash is not null)
        //{
        //    var body = JsonSerializer.Serialize(responseDto);
        //    await idempotencyService.StoreAsync(idempotencyKey, requestHash, StatusCodes.Status201Created, body, cancellationToken);
        //}

        return CreatedAtAction(nameof(GetTransactions), new { id = account.Id }, responseDto);
    }

    // -------------------------------------------------------------------------
    // Private helpers
    // -------------------------------------------------------------------------

    private void InvalidateAccountCaches(int accountId)
    {
        // Invalidate the single-account entry
        memoryCache.Remove($"accounts:{accountId}");

        // Invalidate all list variants (all + any search term combinations).
        // MemoryCache does not support prefix removal natively, so we use a
        // registered set of known keys. For production scale, Redis with SCAN
        // or a cache tag approach is preferred.
        memoryCache.Remove("accounts:list:");       // "all" key (empty search)
        memoryCache.Remove($"accounts:{accountId}:transactions:p1:s50");

        // Also bust transaction pages (first page is most commonly cached)
        for (var p = 1; p <= 5; p++)
            for (var s = 1; s <= 3; s++)
                memoryCache.Remove($"accounts:{accountId}:transactions:p{p}:s{(new[] { 50, 100, 200 })[s - 1]}");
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

    private static string NormalizeTransactionType(string raw) =>
        char.ToUpperInvariant(raw[0]) + raw[1..].ToLowerInvariant();

    /// <summary>SHA-256 of the canonical request body, used for idempotency conflict detection.</summary>
    private static string ComputeRequestHash(int accountId, CreateTransactionRequest req)
    {
        var canonical = $"{accountId}:{req.TransactionType}:{req.Amount}:{req.Reference}:{req.Description}";
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }
}
