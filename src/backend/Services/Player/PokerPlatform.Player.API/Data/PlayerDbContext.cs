using Microsoft.EntityFrameworkCore;

namespace PokerPlatform.Player.API.Data;

public sealed class PlayerDbContext(DbContextOptions<PlayerDbContext> options) : DbContext(options)
{
    public DbSet<PlayerEntity>     Players     => Set<PlayerEntity>();
    public DbSet<PlayerStatsEntity> PlayerStats => Set<PlayerStatsEntity>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<PlayerEntity>(e =>
        {
            e.HasKey(p => p.Id);
            e.HasIndex(p => p.Username).IsUnique();
            e.HasOne(p => p.Stats).WithOne().HasForeignKey<PlayerStatsEntity>(s => s.PlayerId);
        });
    }
}

public sealed class PlayerEntity
{
    public Guid     Id          { get; set; }
    public string   Username    { get; set; } = string.Empty;
    public string   DisplayName { get; set; } = string.Empty;
    public string?  AvatarUrl   { get; set; }
    public string?  CountryCode { get; set; }
    public DateTime CreatedAt   { get; set; } = DateTime.UtcNow;
    public PlayerStatsEntity? Stats { get; set; }
}

public sealed class PlayerStatsEntity
{
    [System.ComponentModel.DataAnnotations.Key]
    public Guid    PlayerId          { get; set; }
    public decimal Vpip              { get; set; }
    public decimal Pfr               { get; set; }
    public decimal AggressionFactor  { get; set; }
    public decimal WinRateBb100      { get; set; }
    public int     TotalHandsPlayed  { get; set; }
    public DateTime UpdatedAt        { get; set; } = DateTime.UtcNow;
}
