using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Payment.API.Data;
using PokerPlatform.Payment.API.Providers;

namespace PokerPlatform.Payment.API.Controllers;

[ApiController]
[Route("api/cashier")]
[Authorize]
public sealed class CashierController(
    PaymentDbContext db,
    IEnumerable<IPaymentProvider> providers,
    ILogger<CashierController> logger) : ControllerBase
{
    private static readonly long DailyDepositLimit = 1000_00; // $1,000/day
    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

    [HttpGet("balance")]
    public async Task<IActionResult> GetBalance()
    {
        var account = await GetOrCreateAccountAsync(CurrentUserId);
        return Ok(new { account.ChipBalance, account.RealBalance });
    }

    [HttpPost("deposit")]
    public async Task<IActionResult> Deposit([FromBody] DepositRequest req)
    {
        var account = await GetOrCreateAccountAsync(CurrentUserId);
        if (account.IsSelfExcluded) return Forbid();

        // Reset daily limit if new day
        if (DateTime.UtcNow >= account.DailyResetAt)
        {
            account.DailyDeposited = 0;
            account.DailyResetAt   = DateTime.UtcNow.Date.AddDays(1);
        }

        if (account.DailyDeposited + req.Amount > DailyDepositLimit)
            return BadRequest(new { Error = "Daily deposit limit exceeded." });

        var provider = providers.FirstOrDefault(p => p.ProviderName == req.Provider)
                       ?? providers.First();

        var result = await provider.ChargeAsync(new PaymentRequest(CurrentUserId, req.Amount, req.PaymentToken, "Deposit"));
        if (!result.Success)
            return BadRequest(new { Error = result.ErrorMessage });

        account.ChipBalance    += req.Amount;
        account.DailyDeposited += req.Amount;
        account.UpdatedAt       = DateTime.UtcNow;

        db.Transactions.Add(new TransactionEntity
        {
            AccountId    = account.Id,
            Type         = TransactionType.Deposit,
            Amount       = req.Amount,
            Status       = TransactionStatus.Completed,
            ProviderRef  = result.ProviderRef,
            ProviderName = provider.ProviderName
        });
        await db.SaveChangesAsync();
        logger.LogInformation("Deposit {Amount} for player {PlayerId}", req.Amount, CurrentUserId);
        return Ok(new { Balance = account.ChipBalance, ProviderRef = result.ProviderRef });
    }

    [HttpPost("withdraw")]
    public async Task<IActionResult> Withdraw([FromBody] WithdrawRequest req)
    {
        var account = await GetOrCreateAccountAsync(CurrentUserId);
        if (account.IsSelfExcluded) return Forbid();
        if (account.ChipBalance < req.Amount)
            return BadRequest(new { Error = "Insufficient balance." });

        account.ChipBalance -= req.Amount;
        account.UpdatedAt    = DateTime.UtcNow;

        db.Transactions.Add(new TransactionEntity
        {
            AccountId = account.Id,
            Type      = TransactionType.Withdrawal,
            Amount    = req.Amount,
            Status    = TransactionStatus.Pending  // processed async (T+1 simulation)
        });
        await db.SaveChangesAsync();
        return Ok(new { Balance = account.ChipBalance, Status = "pending" });
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions([FromQuery] int page = 1, [FromQuery] int limit = 20)
    {
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.PlayerId == CurrentUserId);
        if (account is null) return Ok(new { Items = Array.Empty<object>(), Total = 0 });

        var total = await db.Transactions.CountAsync(t => t.AccountId == account.Id);
        var items = await db.Transactions
            .Where(t => t.AccountId == account.Id)
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * limit)
            .Take(limit)
            .ToListAsync();

        return Ok(new { Items = items, Total = total, Page = page });
    }

    private async Task<AccountEntity> GetOrCreateAccountAsync(Guid playerId)
    {
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.PlayerId == playerId);
        if (account is not null) return account;

        account = new AccountEntity { PlayerId = playerId };
        db.Accounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }
}

public sealed record DepositRequest(long Amount, string Provider, string PaymentToken);
public sealed record WithdrawRequest(long Amount, string Destination);
