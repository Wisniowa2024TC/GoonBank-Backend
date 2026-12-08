using GoonBank.Enums;
using System.ComponentModel.DataAnnotations;

namespace GoonBank.Models;

public class MoneyTransaction
{
    [Key]
    public required string TransactionId { get; set; }
    public required string SourceAccountId { get; set; }
    public string? TargetAccountNo { get; set; } // Nullable for cash deposits / ATM withdrawals
    public decimal Amount { get; set; }
    public TransactionType Type { get; set; } // Transfer, Deposit, Withdrawal, etc.
    public TransactionStatus Status { get; set; }
    public string Title { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
