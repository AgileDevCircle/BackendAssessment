using BackendAssessment.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendAssessment.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Policy = "AdminOnly")]
    public sealed class ReconciliationController(IReconciliationService reconciliationService,
    ILogger<ReconciliationController> logger) : ControllerBase
    {
        /// <summary>
        /// Runs a full ledger reconciliation and returns any balance mismatches.
        ///
        /// This is a synchronous (request-scoped) operation suitable for low-frequency
        /// operational triage. For scheduled runs, wire ReconciliationService into a
        /// hosted background service with a cron-style trigger.
        /// </summary>
        [HttpPost("run")]
        [ProducesResponseType(typeof(Dtos.ReconciliationResultResponse), StatusCodes.Status200OK)]
        public async Task<IActionResult> Run(CancellationToken cancellationToken)
        {
            logger.LogInformation("Manual reconciliation triggered by {User}", User.Identity?.Name ?? "unknown");
            var result = await reconciliationService.RunAsync(cancellationToken);
            return Ok(result);
        }
    }
}