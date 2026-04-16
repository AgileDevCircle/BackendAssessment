using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Models;
using BackendAssessment.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace BackendAssessment.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class AccountsController(
    AppDbContext dbContext,
    IMemoryCache memoryCache,
    IOptions<CacheOptions> cacheOptions,
    ILogger<AccountsController> logger) : ControllerBase
{
    private readonly CacheOptions _cacheOptions = cacheOptions.Value;

    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<BankAccountResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAll([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var cacheKey = $"accounts:list:{search?.Trim().ToLowerInvariant() ?? "all"}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<BankAccountResponse>? cached) && cached is not null)
        {
            return Ok(cached);
        }

        // Deliberately basic query shape to support optimization tasks in the assessment.
        var query = dbContext.BankAccounts.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            query = query.Where(x => x.AccountNumber.Contains(search) || x.AccountName.ToLower().Contains(search.ToLower()));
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
                IsActive = x.IsActive,
                CreatedUtc = x.CreatedUtc
            })
            .ToListAsync(cancellationToken);

        memoryCache.Set(cacheKey, accounts, TimeSpan.FromSeconds(_cacheOptions.AccountsTtlSeconds));
        return Ok(accounts);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(BankAccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken)
    {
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
                IsActive = x.IsActive,
                CreatedUtc = x.CreatedUtc
            })
            .SingleOrDefaultAsync(cancellationToken);

        return account is null ? NotFound() : Ok(account);
    }

    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(BankAccountResponse), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateBankAccountRequest request, CancellationToken cancellationToken)
    {
        if (await dbContext.BankAccounts.AnyAsync(x => x.AccountNumber == request.AccountNumber.Trim(), cancellationToken))
        {
            return Conflict(new { message = "Account number already exists." });
        }

        var account = new BankAccount
        {
            AccountNumber = request.AccountNumber.Trim(),
            AccountName = request.AccountName.Trim(),
            AccountType = request.AccountType.Trim(),
            CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant(),
            Balance = request.OpeningBalance,
            IsActive = true,
            CreatedUtc = DateTime.UtcNow
        };

        dbContext.BankAccounts.Add(account);
        await dbContext.SaveChangesAsync(cancellationToken);

        InvalidateAccountCaches(account.Id);

        return CreatedAtAction(nameof(GetById), new { id = account.Id }, new BankAccountResponse
        {
            Id = account.Id,
            AccountNumber = account.AccountNumber,
            AccountName = account.AccountName,
            AccountType = account.AccountType,
            CurrencyCode = account.CurrencyCode,
            Balance = account.Balance,
            IsActive = account.IsActive,
            CreatedUtc = account.CreatedUtc
        });
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateBankAccountRequest request, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        account.AccountName = request.AccountName.Trim();
        account.AccountType = request.AccountType.Trim();
        account.CurrencyCode = request.CurrencyCode.Trim().ToUpperInvariant();
        account.IsActive = request.IsActive;
        account.UpdatedUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(account.Id);

        return NoContent();
    }

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] PatchAccountStatusRequest request, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        account.IsActive = request.IsActive;
        account.UpdatedUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(id);

        logger.LogInformation("Account {AccountId} status changed to {IsActive} by {User}",
            id,
            request.IsActive,
            User.Identity?.Name ?? "unknown");

        return NoContent();
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        dbContext.BankAccounts.Remove(account);
        await dbContext.SaveChangesAsync(cancellationToken);
        InvalidateAccountCaches(id);

        return NoContent();
    }

    [HttpGet("{id:int}/transactions")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(typeof(IEnumerable<TransactionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransactions(int id, CancellationToken cancellationToken)
    {
        var accountExists = await dbContext.BankAccounts.AnyAsync(x => x.Id == id, cancellationToken);
        if (!accountExists)
        {
            return NotFound();
        }

        var cacheKey = $"accounts:{id}:transactions";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<TransactionResponse>? cached) && cached is not null)
        {
            return Ok(cached);
        }

        var transactions = await dbContext.AccountTransactions.AsNoTracking()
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
                CreatedUtc = x.CreatedUtc
            })
            .ToListAsync(cancellationToken);

        memoryCache.Set(cacheKey, transactions, TimeSpan.FromSeconds(_cacheOptions.AccountTransactionsTtlSeconds));
        return Ok(transactions);
    }

    [HttpPost("{id:int}/transactions")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> CreateTransaction(int id, [FromBody] CreateTransactionRequest request, CancellationToken cancellationToken)
    {
        var account = await dbContext.BankAccounts.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        if (!account.IsActive)
        {
            return BadRequest(new { message = "Cannot post transactions to an inactive account." });
        }

        if (!TransactionType.IsSupported(request.TransactionType))
        {
            return BadRequest(new { message = "Unsupported transaction type. Use Credit or Debit." });
        }

        var normalizedType = char.ToUpperInvariant(request.TransactionType[0]) + request.TransactionType[1..].ToLowerInvariant();

        if (normalizedType == TransactionType.Debit && account.Balance < request.Amount)
        {
            return BadRequest(new { message = "Insufficient funds for debit transaction." });
        }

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
            CreatedUtc = DateTime.UtcNow
        };

        dbContext.AccountTransactions.Add(transaction);
        await dbContext.SaveChangesAsync(cancellationToken);

        InvalidateAccountCaches(id);

        return CreatedAtAction(nameof(GetTransactions), new { id = account.Id }, new TransactionResponse
        {
            Id = transaction.Id,
            BankAccountId = transaction.BankAccountId,
            TransactionType = transaction.TransactionType,
            Amount = transaction.Amount,
            Description = transaction.Description,
            Reference = transaction.Reference,
            CreatedUtc = transaction.CreatedUtc
        });
    }

    private void InvalidateAccountCaches(int accountId)
    {
        memoryCache.Remove("accounts:list:all");
        memoryCache.Remove($"accounts:{accountId}:transactions");
    }
}
