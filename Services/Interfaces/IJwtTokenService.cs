using BackendAssessment.Models;

namespace BackendAssessment.Services.Interfaces;

public interface IJwtTokenService
{
    (string token, DateTime expiresUtc) GenerateToken(User user);
}
