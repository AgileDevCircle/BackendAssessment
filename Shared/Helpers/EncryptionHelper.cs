using BackendAssessment.Dtos;
using System.Security.Cryptography;
using System.Text;

namespace BackendAssessment.Shared.Helpers
{
    public class EncryptionHelper
    {
        /// <summary>SHA-256 of the canonical request body, used for idempotency conflict detection.</summary>
        public static string ComputeRequestHash(int accountId, CreateTransactionRequest req)
        {
            var canonical = $"{accountId}:{req.TransactionType}:{req.Amount}:{req.Reference}:{req.Description}";
            var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
            return Convert.ToHexString(hashBytes).ToLowerInvariant();
        }
    }
}
