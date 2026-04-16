namespace BackendAssessment.Models;

public static class TransactionType
{
    public const string Credit = "Credit";
    public const string Debit = "Debit";

    public static bool IsSupported(string transactionType) =>
        transactionType.Equals(Credit, StringComparison.OrdinalIgnoreCase) ||
        transactionType.Equals(Debit, StringComparison.OrdinalIgnoreCase);
}
