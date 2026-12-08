using System.ComponentModel.DataAnnotations;
using GoonBank.Enums;

namespace GoonBank.DTOs;

public class CreateTransactionRequest : IValidatableObject
{
    [Required]
    public required string SourceAccountId { get; set; } = default!;

    public string? TargetAccountNo { get; set; }

    [Range(0.01, 1_000_000_000, ErrorMessage = "Amount must be greater than 0.")]
    public decimal Amount { get; set; }

    [EnumDataType(typeof(TransactionType))]
    public TransactionType TransactionType { get; set; }

    [StringLength(200)]
    public string Description { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (decimal.Round(Amount, 2) != Amount)
            yield return new ValidationResult(
                "Amount can have at most 2 decimal places.", new[] { nameof(Amount) });

        if (TransactionType == TransactionType.Blih)
        {
            yield return new ValidationResult(
                "BLIH transactions must be created through the BLIH payment flow.", new[] { nameof(TransactionType) });
            yield break;
        }

        if (TransactionType == TransactionType.Transfer)
        {
            if (string.IsNullOrWhiteSpace(TargetAccountNo))
                yield return new ValidationResult(
                    "Target account number is required for transfers.", new[] { nameof(TargetAccountNo) });
        }
        else if (!string.IsNullOrWhiteSpace(TargetAccountNo))
        {
            yield return new ValidationResult(
                "Target account number must not be specified for deposits or withdrawals.", new[] { nameof(TargetAccountNo) });
        }
    }
}
