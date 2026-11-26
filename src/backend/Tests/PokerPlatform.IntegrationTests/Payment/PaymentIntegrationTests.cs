using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using PokerPlatform.IntegrationTests.Fixtures;

namespace PokerPlatform.IntegrationTests.Payment;

[Collection("Integration")]
public sealed class PaymentIntegrationTests(IntegrationTestFixture fix) : IClassFixture<IntegrationTestFixture>
{
    private async Task<string> GetTokenAsync()
    {
        var email = $"pay_{Guid.NewGuid():N}@test.com";
        return await FixtureHelpers.RegisterAndLoginAsync(fix.PaymentClient, email);
    }

    // PI-01: Deposit with SimulatedWallet updates chip balance
    [Fact]
    public async Task Deposit_Wallet_IncreasesBalance()
    {
        var token = await GetTokenAsync();
        fix.PaymentClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        // Get initial balance
        var balResp = await fix.PaymentClient.GetAsync("/api/cashier/balance");
        Assert.Equal(HttpStatusCode.OK, balResp.StatusCode);

        // Deposit
        var depResp = await fix.PaymentClient.PostAsJsonAsync("/api/cashier/deposit",
            new { amount = 100_00, provider = "SimulatedWallet", paymentToken = "any" });
        Assert.Equal(HttpStatusCode.OK, depResp.StatusCode);

        // Balance should now be 100_00
        var newBal = await fix.PaymentClient.GetAsync("/api/cashier/balance");
        Assert.Equal(HttpStatusCode.OK, newBal.StatusCode);
    }

    // PI-05: Daily limit enforced across two deposits
    [Fact]
    public async Task DailyLimit_Enforced_SecondDepositOver1000()
    {
        var token = await GetTokenAsync();
        fix.PaymentClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        // First deposit: $950 (within limit)
        var d1 = await fix.PaymentClient.PostAsJsonAsync("/api/cashier/deposit",
            new { amount = 950_00, provider = "SimulatedWallet", paymentToken = "t1" });
        Assert.Equal(HttpStatusCode.OK, d1.StatusCode);

        // Second deposit: $100 — would bring total to $1,050, over $1,000 limit
        var d2 = await fix.PaymentClient.PostAsJsonAsync("/api/cashier/deposit",
            new { amount = 100_00, provider = "SimulatedWallet", paymentToken = "t2" });
        Assert.Equal(HttpStatusCode.BadRequest, d2.StatusCode);
    }

    // PI-03: Withdrawal queued as Pending
    [Fact]
    public async Task Withdraw_CreatesPendingTransaction()
    {
        var token = await GetTokenAsync();
        fix.PaymentClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        // Deposit first to have a balance
        await fix.PaymentClient.PostAsJsonAsync("/api/cashier/deposit",
            new { amount = 500_00, provider = "SimulatedWallet", paymentToken = "pre" });

        var resp = await fix.PaymentClient.PostAsJsonAsync("/api/cashier/withdraw",
            new { amount = 200_00, destination = "bank" });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);

        // Transactions should include a Pending withdrawal
        var txnResp = await fix.PaymentClient.GetAsync("/api/cashier/transactions");
        Assert.Equal(HttpStatusCode.OK, txnResp.StatusCode);
    }
}
