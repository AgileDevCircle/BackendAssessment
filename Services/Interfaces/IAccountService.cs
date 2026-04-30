using BackendAssessment.Dtos;
using BackendAssessment.Shared;

namespace BackendAssessment.Services.Interfaces
{
    public interface IAccountService
    {
        Task<Response<BankAccountResponse>> CreateAsync(CreateBankAccountRequest request, string? createdBy, CancellationToken cancellationToken = default);
        Task<Response<TransactionResponse>> CreateTransactionAsync(int accountId, CreateTransactionRequest request, string? createdBy, string? idempotencyKey = null, CancellationToken cancellationToken = default);
        Task<Response<string>> DeleteAsync(int id, string? deletedBy, CancellationToken cancellationToken = default);
        Task<Response<PageResponse<BankAccountResponse>>> GetAllAsync(string? search, int page, int pageSize, CancellationToken cancellationToken = default);
        Task<Response<BankAccountResponse>> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Response<PageResponse<TransactionResponse>>> GetTransactionsAsync(int id, int page, int pageSize, CancellationToken token);
        Task<Response<string>> UpdateAsync(int id, UpdateBankAccountRequest request, string? updatedBy, CancellationToken cancellationToken = default);
        Task<Response<string>> UpdateStatus(int id, PatchAccountStatusRequest request, string? userName, CancellationToken cancellationToken);
    }
}
