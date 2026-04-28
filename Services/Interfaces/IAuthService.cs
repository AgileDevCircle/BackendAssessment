using BackendAssessment.Dtos;
using BackendAssessment.Shared;

namespace BackendAssessment.Services.Interfaces
{
    public interface IAuthService
    {
        Task<Response<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    }
}
