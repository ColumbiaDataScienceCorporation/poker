using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;

namespace PokerPlatform.Lobby.API.Data;

public sealed class LobbyDbContext(DbContextOptions<LobbyDbContext> options) : DbContext(options)
{
    public DbSet<TableEntity>     Tables     => Set<TableEntity>();
    public DbSet<TableSeatEntity> TableSeats => Set<TableSeatEntity>();
    public DbSet<WaitlistEntry>   Waitlist   => Set<WaitlistEntry>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<TableEntity>(e =>
        {
            e.HasKey(t => t.Id);
            e.HasIndex(t => new { t.Status, t.TableType });
            e.HasMany(t => t.Seats).WithOne().HasForeignKey(s => s.TableId);
        });
        model.Entity<TableSeatEntity>(e =>
        {
            e.HasKey(s => s.Id);
            e.HasIndex(s => new { s.TableId, s.SeatNumber }).IsUnique();
            // Prevents same player from occupying two seats at the same table (enforced at DB level)
            e.HasIndex(s => new { s.TableId, s.PlayerId }).IsUnique().HasFilter("\"PlayerId\" IS NOT NULL");
        });
    }
}

public sealed class TableEntity
{
    public Guid        Id         { get; set; } = Guid.NewGuid();
    public string      Name       { get; set; } = string.Empty;
    public GameType    GameType   { get; set; } = GameType.TexasHoldem;
    public TableType   TableType  { get; set; }
    public long        MinBuyIn   { get; set; }
    public long        MaxBuyIn   { get; set; }
    public long        SmallBlind { get; set; }
    public long        BigBlind   { get; set; }
    public int         MaxSeats   { get; set; } = 9;
    public TableStatus Status     { get; set; } = TableStatus.Waiting;
    public DateTime    CreatedAt  { get; set; } = DateTime.UtcNow;
    public List<TableSeatEntity> Seats { get; set; } = [];
}

public sealed class TableSeatEntity
{
    public Guid    Id           { get; set; } = Guid.NewGuid();
    public Guid    TableId      { get; set; }
    public int     SeatNumber   { get; set; }
    public Guid?   PlayerId     { get; set; }
    public string? DisplayName  { get; set; }
    public long    Stack        { get; set; }
    public bool    IsSittingOut { get; set; }
}

public sealed class WaitlistEntry
{
    public Guid     Id        { get; set; } = Guid.NewGuid();
    public Guid     TableId   { get; set; }
    public Guid     PlayerId  { get; set; }
    public DateTime JoinedAt  { get; set; } = DateTime.UtcNow;
}
