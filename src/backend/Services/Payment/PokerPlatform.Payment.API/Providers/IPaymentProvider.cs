namespace PokerPlatform.Payment.API.Providers;

public sealed record PaymentRequest(Guid PlayerId, long AmountCents, string PaymentToken, string? Description);
public sealed record PaymentResult(bool Success, string? ProviderRef, string? ErrorMessage);
public sealed record BalanceCheckResult(bool Success, long AvailableCents);

public interface IPaymentProvider
{
    string ProviderName { get; }
    Task<PaymentResult>      ChargeAsync(PaymentRequest request, CancellationToken ct = default);
    Task<PaymentResult>      RefundAsync(string providerRef, long amountCents, CancellationToken ct = default);
    Task<BalanceCheckResult> CheckBalanceAsync(string accountRef, CancellationToken ct = default);
}
