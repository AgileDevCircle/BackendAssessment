using BackendAssessment.Data;
using BackendAssessment.Dtos;
using BackendAssessment.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BackendAssessment.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AuthController(
    AppDbContext dbContext,
    IJwtTokenService jwtTokenService,
    ILogger<AuthController> logger) : ControllerBase
{
    [HttpPost("login")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users
            .SingleOrDefaultAsync(u => u.Username == request.Username && u.IsActive, cancellationToken);

        if (user is null)
        {
            logger.LogInformation("Login failed for unknown user {Username}", request.Username);
            return Unauthorized(new { message = "Invalid username or password." });
        }

        var hasher = new PasswordHasher<Models.User>();
        var passwordCheck = hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (passwordCheck == PasswordVerificationResult.Failed)
        {
            logger.LogInformation("Login failed for user {Username}", request.Username);
            return Unauthorized(new { message = "Invalid username or password." });
        }

        var (token, expiresUtc) = jwtTokenService.GenerateToken(user);
        return Ok(new AuthResponse
        {
            AccessToken = token,
            ExpiresUtc = expiresUtc,
            Username = user.Username,
            Role = user.Role
        });
    }
}
