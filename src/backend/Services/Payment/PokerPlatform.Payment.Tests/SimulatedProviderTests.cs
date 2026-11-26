using PokerPlatform.Payment.API.Providers;

namespace PokerPlatform.Payment.Tests;

public class SimulatedProviderTests
{
    // ── Luhn validation ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("4532015112830366", true)]   // valid Visa
    [InlineData("4532015112830367", false)]  // last digit off
    [InlineData("4111111111111111", true)]   // classic test Visa
    [InlineData("1234567890123456", false)]  // random invalid
    [InlineData("123",              false)]  // too short
    public async Task CardProvider_RespectsLuhn(string cardNumber, bool expectSuccess)
    {
        var provider = new SimulatedCardProvider();
        var req = new PaymentRequest(Guid.NewGuid(), 10_00, cardNumber, "test");

        // Run enough times to avoid flaky failures from the 5% random decline
        bool anySuccess = false;
        for (int i = 0; i < 20; i++)
        {
            var result = await provider.ChargeAsync(req);
            if (result.Success) { anySuccess = true; break; }
        }

        Assert.Equal(expectSuccess, anySuccess);
    }

    [Fact]
    public async Task CardProvider_ReturnsProviderRef_OnSuccess()
    {
        var provider = new SimulatedCardProvider();
        // 4111111111111111 is a known-valid Luhn number; run until one succeeds
        var req = new PaymentRequest(Guid.NewGuid(), 50_00, "4111111111111111", "deposit");

        PaymentResult? success = null;
        for (int i = 0; i < 50 && success is null; i++)
        {
            var r = await provider.ChargeAsync(req);
            if (r.Success) success = r;
        }

        Assert.NotNull(success);
        Assert.StartsWith("SC-", success.ProviderRef);
    }

    [Fact]
    public async Task WalletProvider_AlwaysSucceeds()
    {
        var provider = new SimulatedWalletProvider();
        var req = new PaymentRequest(Guid.NewGuid(), 100_00, "any-token", "deposit");

        for (int i = 0; i < 10; i++)
        {
            var result = await provider.ChargeAsync(req);
            Assert.True(result.Success);
            Assert.StartsWith("SW-", result.ProviderRef);
        }
    }

    [Fact]
    public async Task WalletProvider_Refund_AlwaysSucceeds()
    {
        var provider = new SimulatedWalletProvider();
        var result = await provider.RefundAsync("SW-abc123", 50_00);
        Assert.True(result.Success);
        Assert.StartsWith("SWR-", result.ProviderRef);
    }

    [Fact]
    public async Task BankProvider_ReturnsProviderRef_OnSuccess()
    {
        var provider = new SimulatedBankProvider();
        var req = new PaymentRequest(Guid.NewGuid(), 200_00, "any-token", "deposit");

        PaymentResult? success = null;
        for (int i = 0; i < 20 && success is null; i++)
        {
            var r = await provider.ChargeAsync(req);
            if (r.Success) success = r;
        }

        Assert.NotNull(success);
        Assert.StartsWith("SB-", success.ProviderRef);
    }

    // ── Rake calculation (re-tested in context of payment) ───────────────────

    [Theory]
    [InlineData(1000_00, 50_00)]   // $1000 pot → $50 rake (5%)
    [InlineData(100_00,  5_00)]    // $100 pot  → $5 rake
    [InlineData(20000_00, 500_00)] // $20k pot  → capped at $500
    [InlineData(0, 0)]             // empty pot → zero rake
    public void RakeCalculation_IsCorrect(long pot, long expectedRake)
    {
        var rake = PokerPlatform.GameEngine.Core.Engine.PotCalculator.CalculateRake(pot);
        Assert.Equal(expectedRake, rake);
    }
}
