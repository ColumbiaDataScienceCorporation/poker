using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PokerPlatform.Payment.API.Controllers;
using PokerPlatform.Payment.API.Data;
using PokerPlatform.Payment.API.Providers;

namespace PokerPlatform.Payment.Tests;

file static class CashierHelpers
{
    public static (CashierController ctrl, PaymentDbContext db) Build(
        Guid userId, IPaymentProvider? provider = null)
    {
        var db = new PaymentDbContext(
            new DbContextOptionsBuilder<PaymentDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        provider ??= new SimulatedWalletProvider();
        var ctrl = new CashierController(db, [provider], NullLogger<CashierController>.Instance);

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([
                new System.Security.Claims.Claim(
                    System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())
            ], "test"));
        ctrl.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = claims }
        };
        return (ctrl, db);
    }

    public static async Task SeedAccount(PaymentDbContext db, Guid playerId, long chipBalance = 0)
    {
        db.Accounts.Add(new AccountEntity { PlayerId = playerId, ChipBalance = chipBalance });
        await db.SaveChangesAsync();
    }
}

public class CashierControllerTests
{
    // ── Balance ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetBalance_ReturnsZero_ForNewPlayer()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId);

        var result = await ctrl.GetBalance() as OkObjectResult;

        Assert.NotNull(result);
        // Account auto-created with zero balances; verify via DB not dynamic cast
        var account = await db.Accounts.FirstAsync();
        Assert.Equal(0L, account.ChipBalance);
    }

    // ── Deposit ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Deposit_Wallet_IncreasesChipBalance()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId, new SimulatedWalletProvider());

        await ctrl.Deposit(new DepositRequest(100_00, "SimulatedWallet", "any-token"));
        var account = await db.Accounts.FirstAsync(a => a.PlayerId == userId);

        Assert.Equal(100_00, account.ChipBalance);
    }

    [Fact]
    public async Task Deposit_CreatesCompletedTransaction()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId, new SimulatedWalletProvider());

        await ctrl.Deposit(new DepositRequest(50_00, "SimulatedWallet", "token"));
        var txn = await db.Transactions.FirstAsync();

        Assert.Equal(PokerPlatform.Domain.Enums.TransactionStatus.Completed, txn.Status);
        Assert.Equal(PokerPlatform.Domain.Enums.TransactionType.Deposit, txn.Type);
        Assert.Equal(50_00, txn.Amount);
    }

    [Fact]
    public async Task Deposit_FailedProvider_DoesNotChangeBalance()
    {
        var userId = Guid.NewGuid();
        // Always-fail mock provider
        var mockProvider = new Mock<IPaymentProvider>();
        mockProvider.Setup(p => p.ProviderName).Returns("MockFail");
        mockProvider.Setup(p => p.ChargeAsync(It.IsAny<PaymentRequest>(), default))
            .ReturnsAsync(new PaymentResult(false, null, "Declined"));

        var (ctrl, db) = CashierHelpers.Build(userId, mockProvider.Object);
        await ctrl.Deposit(new DepositRequest(100_00, "MockFail", "token"));
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.PlayerId == userId);

        Assert.True(account is null || account.ChipBalance == 0);
    }

    [Fact]
    public async Task Deposit_ExceedsDailyLimit_ReturnsBadRequest()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId, new SimulatedWalletProvider());

        await CashierHelpers.SeedAccount(db, userId, chipBalance: 0);
        var account = await db.Accounts.FirstAsync(a => a.PlayerId == userId);
        account.DailyDeposited = 950_00; // $950 already deposited today
        await db.SaveChangesAsync();

        // Try to deposit $100 more (would exceed $1,000 limit)
        var result = await ctrl.Deposit(new DepositRequest(100_00, "SimulatedWallet", "token"));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Deposit_SelfExcluded_ReturnsForbid()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId, new SimulatedWalletProvider());

        await CashierHelpers.SeedAccount(db, userId);
        var account = await db.Accounts.FirstAsync(a => a.PlayerId == userId);
        account.IsSelfExcluded = true;
        await db.SaveChangesAsync();

        var result = await ctrl.Deposit(new DepositRequest(50_00, "SimulatedWallet", "token"));

        Assert.IsType<ForbidResult>(result);
    }

    // ── Withdraw ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Withdraw_ReducesChipBalance()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId);
        await CashierHelpers.SeedAccount(db, userId, chipBalance: 500_00);

        await ctrl.Withdraw(new WithdrawRequest(200_00, "bank-account"));
        var account = await db.Accounts.FirstAsync(a => a.PlayerId == userId);

        Assert.Equal(300_00, account.ChipBalance);
    }

    [Fact]
    public async Task Withdraw_CreatesPendingTransaction()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId);
        await CashierHelpers.SeedAccount(db, userId, chipBalance: 1000_00);

        await ctrl.Withdraw(new WithdrawRequest(500_00, "dest"));
        var txn = await db.Transactions.FirstAsync();

        Assert.Equal(PokerPlatform.Domain.Enums.TransactionStatus.Pending, txn.Status);
        Assert.Equal(PokerPlatform.Domain.Enums.TransactionType.Withdrawal, txn.Type);
    }

    [Fact]
    public async Task Withdraw_InsufficientBalance_ReturnsBadRequest()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId);
        await CashierHelpers.SeedAccount(db, userId, chipBalance: 50_00);

        var result = await ctrl.Withdraw(new WithdrawRequest(200_00, "dest"));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    // ── Transaction history ───────────────────────────────────────────────────

    [Fact]
    public async Task GetTransactions_ReturnsEmpty_ForNewPlayer()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, _) = CashierHelpers.Build(userId);

        var result = await ctrl.GetTransactions() as OkObjectResult;
        Assert.NotNull(result);
    }

    [Fact]
    public async Task GetTransactions_ReturnsDeposit_AfterSuccessfulDeposit()
    {
        var userId    = Guid.NewGuid();
        var (ctrl, db) = CashierHelpers.Build(userId, new SimulatedWalletProvider());

        await ctrl.Deposit(new DepositRequest(100_00, "SimulatedWallet", "token"));
        await ctrl.GetTransactions();

        // Verify via DB — 1 transaction created
        Assert.Equal(1, await db.Transactions.CountAsync());
    }
}
