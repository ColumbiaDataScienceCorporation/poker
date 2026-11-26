namespace PokerPlatform.Payment.API.Providers;

// Simulates a card payment gateway with 95% success rate and Luhn validation
public sealed class SimulatedCardProvider : IPaymentProvider
{
    private static readonly Random _rng = new();
    public string ProviderName => "SimulatedCard";

    public async Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default)
    {
        await Task.Delay(Random.Shared.Next(100, 500), ct); // simulate network latency
        if (!PassesLuhn(request.PaymentToken))
            return new PaymentResult(false, null, "Card number failed Luhn check.");
        bool success = Random.Shared.NextDouble() < 0.95;
        return success
            ? new PaymentResult(true, $"SC-{Guid.NewGuid():N}", null)
            : new PaymentResult(false, null, "Card declined by issuer.");
    }

    public async Task<PaymentResult> RefundAsync(string providerRef, long amountCents, CancellationToken ct = default)
    {
        await Task.Delay(100, ct);
        return new PaymentResult(true, $"SCR-{Guid.NewGuid():N}", null);
    }

    public Task<BalanceCheckResult> CheckBalanceAsync(string accountRef, CancellationToken ct = default) =>
        Task.FromResult(new BalanceCheckResult(true, 10_000_00)); // simulated $10,000 available

    private static bool PassesLuhn(string number)
    {
        var digits = number.Where(char.IsDigit).Select(c => c - '0').ToArray();
        if (digits.Length < 13) return false;
        int sum = 0;
        for (int i = 0; i < digits.Length; i++)
        {
            int d = digits[^(i + 1)];
            if (i % 2 == 1) { d *= 2; if (d > 9) d -= 9; }
            sum += d;
        }
        return sum % 10 == 0;
    }
}

// Simulates bank transfer with T+1 delay and 98% success rate
public sealed class SimulatedBankProvider : IPaymentProvider
{
    public string ProviderName => "SimulatedBank";

    public async Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default)
    {
        await Task.Delay(Random.Shared.Next(2000, 5000), ct);
        bool success = Random.Shared.NextDouble() < 0.98;
        return success
            ? new PaymentResult(true, $"SB-{Guid.NewGuid():N}", null)
            : new PaymentResult(false, null, "Bank transfer failed.");
    }

    public async Task<PaymentResult> RefundAsync(string providerRef, long amountCents, CancellationToken ct = default)
    {
        await Task.Delay(1000, ct);
        return new PaymentResult(true, $"SBR-{Guid.NewGuid():N}", null);
    }

    public Task<BalanceCheckResult> CheckBalanceAsync(string accountRef, CancellationToken ct = default) =>
        Task.FromResult(new BalanceCheckResult(true, 50_000_00));
}

// Simulated instant e-wallet — always succeeds
public sealed class SimulatedWalletProvider : IPaymentProvider
{
    public string ProviderName => "SimulatedWallet";

    public async Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default)
    {
        await Task.Delay(50, ct);
        return new PaymentResult(true, $"SW-{Guid.NewGuid():N}", null);
    }

    public async Task<PaymentResult> RefundAsync(string providerRef, long amountCents, CancellationToken ct = default)
    {
        await Task.Delay(50, ct);
        return new PaymentResult(true, $"SWR-{Guid.NewGuid():N}", null);
    }

    public Task<BalanceCheckResult> CheckBalanceAsync(string accountRef, CancellationToken ct = default) =>
        Task.FromResult(new BalanceCheckResult(true, 100_000_00));
}
