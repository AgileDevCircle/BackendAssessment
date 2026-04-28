using BackendAssessment.Dtos;
using BackendAssessment.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BackendAssessment.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = "ManagerOrAdmin")]
public sealed class CryptoController(IAesEncryptionService aesEncryptionService) : ControllerBase
{
    [HttpPost("encrypt")]
    [ProducesResponseType(typeof(EncryptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult Encrypt([FromBody] EncryptRequest request)
    {
        var cipherText = aesEncryptionService.Encrypt(request.PlainText);
        return Ok(new EncryptResponse { CipherText = cipherText });
    }

    [HttpPost("decrypt")]
    [ProducesResponseType(typeof(DecryptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult Decrypt([FromBody] DecryptRequest request)
    {
        var plainText = aesEncryptionService.Decrypt(request.CipherText);
        return Ok(new DecryptResponse { PlainText = plainText });
    }
}
