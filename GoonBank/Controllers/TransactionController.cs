using GoonBank;
using GoonBank.DTOs;
using GoonBank.Enums;
using GoonBank.Extensions;
using GoonBank.Models;
using GoonBank.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GoonBank.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class TransactionController : ControllerBase
{
    private readonly JewBankDbContext _dbContext;
    private readonly IAuditService _auditService;

    public TransactionController(JewBankDbContext context, IAuditService auditService)
    {
        _dbContext = context;
        _auditService = auditService;
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetTransaction(string id)
    {
        var transaction = await _dbContext.Transactions.FindAsync(id);

        if (transaction == null)
        {
            return NotFound(new { message = "Transaction not found." });
        }

        var currentUserId = User.GetAccountId();
        if (currentUserId != transaction.SourceAccountId)
        {
            if (string.IsNullOrWhiteSpace(transaction.TargetAccountNo))
            {
                return Forbid();
            }

            var currentUserAccountNo = User.GetAccountNo();
            if (string.IsNullOrEmpty(currentUserAccountNo) && !string.IsNullOrEmpty(currentUserId))
            {
                currentUserAccountNo = await _dbContext.Accounts
                    .Where(a => a.AccountId == currentUserId)
                    .Select(a => a.AccountNo)
                    .FirstOrDefaultAsync();
            }

            if (!string.Equals(currentUserAccountNo, transaction.TargetAccountNo, StringComparison.Ordinal))
            {
                return Forbid();
            }
        }

        return Ok(transaction);
    }

    [HttpPost]
    public async Task<IActionResult> CreateTransaction([FromBody] CreateTransactionRequest request)
    {
        var currentUserId = User.GetAccountId();
        if (currentUserId != request.SourceAccountId)
        {
            return Forbid();
        }

        if (request.TransactionType == TransactionType.Blih)
        {
            return BadRequest(new { message = "BLIH transactions must be created through the BLIH payment flow." });
        }

        var sourceAccount = await _dbContext.Accounts.FindAsync(request.SourceAccountId);
        if (sourceAccount == null)
        {
            return BadRequest(new { message = "Source account not found." });
        }

        if (sourceAccount.Status != AccountStatus.Active)
        {
            return BadRequest(new { message = $"Source account is not active (status: {sourceAccount.Status})." });
        }

        string? normalizedTargetAccountNo = null;

        // Validate target account for transfers by account number
        if (request.TransactionType == TransactionType.Transfer)
        {
            normalizedTargetAccountNo = request.TargetAccountNo?.Trim();
            if (string.IsNullOrWhiteSpace(normalizedTargetAccountNo))
            {
                return BadRequest(new { message = "Target account number is required for transfers." });
            }

            if (string.Equals(sourceAccount.AccountNo, normalizedTargetAccountNo, StringComparison.Ordinal))
            {
                return BadRequest(new { message = "Source and target accounts must differ." });
            }

            var targetAccount = await _dbContext.Accounts
                .FirstOrDefaultAsync(a => a.AccountNo == normalizedTargetAccountNo);
            if (targetAccount == null)
            {
                return BadRequest(new { message = "Target account not found." });
            }

            if (targetAccount.Status != AccountStatus.Active)
            {
                return BadRequest(new { message = $"Target account is not active (status: {targetAccount.Status})." });
            }

            if (!string.Equals(sourceAccount.Currency, targetAccount.Currency, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { message = $"Cross-currency transfers are not supported. Source: {sourceAccount.Currency}, Target: {targetAccount.Currency}." });
            }
        }

        var transaction = new MoneyTransaction
        {
            TransactionId = Guid.NewGuid().ToString(),
            Amount = request.Amount,
            SourceAccountId = request.SourceAccountId,
            TargetAccountNo = normalizedTargetAccountNo,
            Type = request.TransactionType,
            Title = request.Description,
            Status = TransactionStatus.Pending,
            CreatedAt = DateTime.UtcNow
        };

        await _dbContext.Transactions.AddAsync(transaction);
        await _dbContext.SaveChangesAsync();

        await _auditService.LogAsync(
            AuditEntityType.Transaction,
            transaction.TransactionId,
            AuditAction.Create,
            ActorType.Customer,
            customerId: sourceAccount.AccountId,
            details: new { transaction.Amount, transaction.Type, transaction.SourceAccountId, transaction.TargetAccountNo });

        return CreatedAtAction(nameof(GetTransaction), new { id = transaction.TransactionId }, transaction);
    }

    [HttpPatch("{id}")]
    public async Task<ActionResult> ChangeTransactionStatus(string id, [FromBody] TransactionStatus status)
    {
        var transaction = await _dbContext.Transactions.FindAsync(id);

        if (transaction == null)
        {
            return NotFound(new { message = $"Transaction with ID {id} not found." });
        }

        var currentUserId = User.GetAccountId();
        if (currentUserId != transaction.SourceAccountId)
        {
            return Forbid();
        }

        if (transaction.Status != TransactionStatus.Pending)
        {
            return BadRequest(new { message = $"Cannot modify status of a transaction that is already {transaction.Status}." });
        }

        if (status == TransactionStatus.Completed)
        {
            return BadRequest(new { message = "Transactions can only be completed via the execution endpoint." });
        }

        transaction.Status = status;
        await _dbContext.SaveChangesAsync();

        await _auditService.LogAsync(
            AuditEntityType.Transaction,
            transaction.TransactionId,
            AuditAction.Update,
            details: new { NewStatus = status });

        return Ok(new { message = $"Transaction status changed to {transaction.Status}." });
    }

    [HttpPost("{id}/cancel")]
    public async Task<ActionResult> CancelTransaction(string id)
    {
        var transaction = await _dbContext.Transactions.FindAsync(id);

        if (transaction == null)
        {
            return NotFound(new { message = $"Transaction with ID {id} not found." });
        }

        var currentUserId = User.GetAccountId();
        if (currentUserId != transaction.SourceAccountId)
        {
            return Forbid();
        }

        if (transaction.Status != TransactionStatus.Pending)
        {
            return BadRequest(new { message = $"Cannot cancel a transaction that is already {transaction.Status}." });
        }

        transaction.Status = TransactionStatus.Failed;
        await _dbContext.SaveChangesAsync();

        await _auditService.LogAsync(
            AuditEntityType.Transaction,
            transaction.TransactionId,
            AuditAction.Update,
            details: new { Action = "Cancelled" });

        return Ok(new { message = "Transaction cancelled successfully." });
    }

    [HttpPut("{id}/execute")]
    public async Task<IActionResult> ExecuteTransaction(string id)
    {
        var transaction = await _dbContext.Transactions.FindAsync(id);

        if (transaction == null)
        {
            return NotFound(new { message = $"Transaction with ID {id} not found." });
        }

        var currentUserId = User.GetAccountId();
        if (currentUserId != transaction.SourceAccountId)
        {
            return Forbid();
        }

        await using var dbTransaction = await _dbContext.Database.BeginTransactionAsync();

        try
        {
            if (transaction.Type == TransactionType.Blih)
            {
                return BadRequest(new { message = "BLIH transactions must be executed through the BLIH payment flow." });
            }

            // Double execution check
            if (transaction.Status != TransactionStatus.Pending)
            {
                return Conflict(new { message = $"Transaction is already {transaction.Status}." });
            }

            var sourceAccount = await _dbContext.Accounts.FindAsync(transaction.SourceAccountId);

            if (sourceAccount == null)
            {
                transaction.Status = TransactionStatus.Failed;
                await _dbContext.SaveChangesAsync();
                await dbTransaction.CommitAsync();
                return BadRequest(new { message = "Source account not found." });
            }

            if (sourceAccount.Status != AccountStatus.Active)
            {
                transaction.Status = TransactionStatus.Failed;
                await _dbContext.SaveChangesAsync();
                await dbTransaction.CommitAsync();
                return BadRequest(new { message = $"Source account is not active (status: {sourceAccount.Status})." });
            }

            switch (transaction.Type)
            {
                case TransactionType.Transfer:
                {
                    if (sourceAccount.Balance < transaction.Amount)
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, "Transaction amount exceeds account balance.");
                    }

                    if (string.IsNullOrWhiteSpace(transaction.TargetAccountNo))
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, "Target account number is missing.");
                    }

                    if (string.Equals(sourceAccount.AccountNo, transaction.TargetAccountNo, StringComparison.Ordinal))
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, "Source and target accounts must differ.");
                    }

                    var targetAccount = await _dbContext.Accounts
                        .FirstOrDefaultAsync(a => a.AccountNo == transaction.TargetAccountNo);
                    if (targetAccount == null)
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, "Target account not found.");
                    }

                    if (targetAccount.Status != AccountStatus.Active)
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, $"Target account is not active (status: {targetAccount.Status}).");
                    }

                    if (!string.Equals(sourceAccount.Currency, targetAccount.Currency, StringComparison.OrdinalIgnoreCase))
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, $"Currency mismatch between accounts ({sourceAccount.Currency} vs {targetAccount.Currency}).");
                    }

                    sourceAccount.Balance -= transaction.Amount;
                    targetAccount.Balance += transaction.Amount;
                    break;
                }
                case TransactionType.Deposit:
                {
                    sourceAccount.Balance += transaction.Amount;
                    break;
                }
                case TransactionType.Withdrawal:
                {
                    if (sourceAccount.Balance < transaction.Amount)
                    {
                        return await FailTransactionAsync(transaction, dbTransaction, "Transaction amount exceeds account balance.");
                    }

                    sourceAccount.Balance -= transaction.Amount;
                    break;
                }
                default:
                    return await FailTransactionAsync(transaction, dbTransaction, "Transaction type not supported.");
            }

            transaction.Status = TransactionStatus.Completed;
            await _dbContext.SaveChangesAsync();
            await dbTransaction.CommitAsync();

            await _auditService.LogAsync(
                AuditEntityType.Transaction,
                transaction.TransactionId,
                AuditAction.Update,
                customerId: sourceAccount.AccountId,
                details: new { Status = transaction.Status, transaction.Amount, transaction.Type });

            return Ok(transaction);
        }
        catch (Exception)
        {
            await dbTransaction.RollbackAsync();
            throw;
        }
    }

    private async Task<IActionResult> FailTransactionAsync(
        MoneyTransaction transaction,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction dbTransaction,
        string message)
    {
        transaction.Status = TransactionStatus.Failed;
        await _dbContext.SaveChangesAsync();
        await dbTransaction.CommitAsync();
        return BadRequest(new { message });
    }
}
