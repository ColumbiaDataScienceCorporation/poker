using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;

namespace PokerPlatform.Payment.API.Data;

public sealed class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<AccountEntity>     Accounts     => Set<AccountEntity>();
    public DbSet<TransactionEntity> Transactions => Set<TransactionEntity>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<AccountEntity>(e =>
        {
            e.HasKey(a => a.Id);
            e.HasIndex(a => a.PlayerId).IsUnique();
        });
        model.Entity<TransactionEntity>(e =>
        {
            e.HasKey(t => t.Id);
            e.HasIndex(t => new { t.AccountId, t.CreatedAt });
        });
    }
}

public sealed class AccountEntity
{
    public Guid     Id           { get; set; } = Guid.NewGuid();
    public Guid     PlayerId     { get; set; }
    public long     ChipBalance  { get; set; }  // cents
    public long     RealBalance  { get; set; }  // simulated fiat cents
    public long     DailyDeposited { get; set; }
    public DateTime DailyResetAt  { get; set; } = DateTime.UtcNow.Date.AddDays(1);
    public bool     IsSelfExcluded { get; set; }
    public DateTime UpdatedAt    { get; set; } = DateTime.UtcNow;
}

public sealed class TransactionEntity
{
    public Guid              Id          { get; set; } = Guid.NewGuid();
    public Guid              AccountId   { get; set; }
    public TransactionType   Type        { get; set; }
    public long              Amount      { get; set; }
    public TransactionStatus Status      { get; set; }
    public string?           ProviderRef { get; set; }
    public string?           ProviderName { get; set; }
    public DateTime          CreatedAt   { get; set; } = DateTime.UtcNow;
}
