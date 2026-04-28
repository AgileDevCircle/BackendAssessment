using BackendAssessment.Dtos;
using BackendAssessment.Options;
using BackendAssessment.Services.Interfaces;
using BackendAssessment.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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
    IIdempotencyService idempotencyService,
    IAccountService accountService) : ControllerBase
{
    private readonly IIdempotencyService _idempotencyService = idempotencyService;
    private readonly IAccountService _accountService = accountService;

    [HttpGet]
    [ProducesResponseType(typeof(PageResponse<BankAccountResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAllAsync([FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
    CancellationToken cancellationToken = default)
    {
        var response = await _accountService.GetAllAsync(search, page, pageSize, cancellationToken);
        return StatusCode(response.StatusCode, response);

    }

    /// <summary>Returns a single bank account by ID.</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(BankAccountResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken)
    {
        var response = await _accountService.GetByIdAsync(id, cancellationToken);
        return StatusCode(response.StatusCode, response);
    }

    /// <summary>Creates a new bank account. Admin only.</summary>
    [HttpPost]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(BankAccountResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] CreateBankAccountRequest request, CancellationToken cancellationToken)
    {
        var response = await _accountService.CreateAsync(request, User?.Identity?.Name, cancellationToken);
        return StatusCode(response.StatusCode, response);

    }

    /// <summary>Updates a bank account's metadata. Admin only.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateBankAccountRequest request, CancellationToken cancellationToken)
    {
        var response = await _accountService.UpdateAsync(id, request, User?.Identity?.Name, cancellationToken);
        return StatusCode(response.StatusCode, response);

    }


    /// <summary>Updates the active/inactive status of an account. Manager or Admin.</summary>
    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] PatchAccountStatusRequest request, CancellationToken cancellationToken)
    {
        var response = await _accountService.UpdateStatus(id, request, User?.Identity?.Name, cancellationToken);
        return StatusCode(response.StatusCode, response);
    }

    /// <summary>Deletes a bank account. Admin only.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var response = await _accountService.DeleteAsync(id, User?.Identity?.Name, cancellationToken);

        return StatusCode(response.StatusCode, response);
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
    [ProducesResponseType(typeof(PageResponse<TransactionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransactions(int id, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken cancellationToken = default)
    {
        var transactions = await _accountService.GetTransactionsAsync(id, page, pageSize, cancellationToken);
        if (!transactions.Successful)
        {
            return StatusCode(transactions.StatusCode);
        }

        return Ok(transactions.Data);
    }

    [HttpPost("{id:int}/transactions")]
    [Authorize(Policy = "ManagerOrAdmin")]
    [ProducesResponseType(typeof(TransactionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateTransaction(int id, [FromBody] CreateTransactionRequest request, CancellationToken cancellationToken)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault();

        // Quick header validation
        if (!string.IsNullOrWhiteSpace(idempotencyKey) && idempotencyKey.Length > 128)
            return BadRequest("Idempotency-Key must not exceed 128 characters.");

        var result = await _accountService.CreateTransactionAsync(
            accountId: id,
            request: request, 
            createdBy: User?.Identity?.Name,
            idempotencyKey: idempotencyKey,
            cancellationToken: cancellationToken);

        // Handle idempotent response
        if (result.IsIdempotentResponse)
        {
            Response.StatusCode = result.StatusCode;
            Response.ContentType = "application/json";
            await Response.WriteAsync(result.ResponseBody ?? "", cancellationToken);
            return new EmptyResult();
        }

        if (result.StatusCode == StatusCodes.Status201Created && result.Data is not null)
        {
            return CreatedAtAction(nameof(GetTransactions), new { id = id }, result.Data);
        }

        return StatusCode(result.StatusCode, result);
    }
}
