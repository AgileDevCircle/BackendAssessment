using BackendAssessment.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendAssessment.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "ManagerOrAdmin")]
public sealed class IntegrationsController(IExternalPostService externalPostService) : ControllerBase
{
    [HttpGet("posts")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPosts(CancellationToken cancellationToken)
    {
        var posts = await externalPostService.GetPostsAsync(cancellationToken);
        return Ok(posts);
    }
}
