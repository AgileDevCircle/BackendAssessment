using BackendAssessment.Models;

namespace BackendAssessment.Services;

public interface IJwtTokenService
{
    (string token, DateTime expiresUtc) GenerateToken(User user);
}
