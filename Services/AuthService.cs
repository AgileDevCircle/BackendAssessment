using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Services.Interfaces;
using BackendAssessment.Shared;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BackendAssessment.Services
{
    public class AuthService : IAuthService
    {
        private readonly AppDbContext _dbContext;
        private readonly ILogger<AuthService> _logger;
        private readonly IJwtTokenService _jwtTokenService;

        public AuthService(AppDbContext dbContext, ILogger<AuthService> logger, IJwtTokenService jwtTokenService)
        {
            _dbContext = dbContext;
            _logger = logger;
            _jwtTokenService = jwtTokenService;
        }

        public async Task<Response<AuthResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
        {
            var user = await _dbContext.Users
                .SingleOrDefaultAsync(u => u.Username == request.Username && u.IsActive, cancellationToken);

            if (user is null)
            {
                _logger.LogInformation("Login failed for unknown user {Username}", request.Username);
                return Response<AuthResponse>.Failure("Invalid username or password.", StatusCodes.Status401Unauthorized);
            }

            var hasher = new PasswordHasher<Models.User>();
            var passwordCheck = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);

            if (passwordCheck == PasswordVerificationResult.Failed)
            {
                _logger.LogInformation("Login failed for user {Username}", request.Username);
                return Response<AuthResponse>.Failure("Invalid username or password.", StatusCodes.Status401Unauthorized);
            }

            var (token, expiresUtc) = _jwtTokenService.GenerateToken(user);

            var authResponse = new AuthResponse
            {
                AccessToken = token,
                ExpiresUtc = expiresUtc,
                Username = user.Username,
                Role = user.Role
            };

            return Response<AuthResponse>.Success(authResponse, StatusCodes.Status200OK);
        }
    }
}
