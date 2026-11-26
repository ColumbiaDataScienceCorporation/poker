using Microsoft.EntityFrameworkCore;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Lobby.API.Controllers;
using PokerPlatform.Lobby.API.Data;

namespace PokerPlatform.Lobby.Tests;

public class LobbyControllerTests
{
    private static LobbyDbContext BuildDbContext() =>
        new(new DbContextOptionsBuilder<LobbyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static TableEntity SeedTable(LobbyDbContext db, int maxSeats = 9)
    {
        var table = new TableEntity
        {
            Name       = "Test Table",
            TableType  = TableType.Ring,
            SmallBlind = 50,
            BigBlind   = 100,
            MinBuyIn   = 5000,
            MaxBuyIn   = 20000,
            MaxSeats   = maxSeats,
            Status     = TableStatus.Waiting,
            Seats      = Enumerable.Range(1, maxSeats)
                            .Select(i => new TableSeatEntity { SeatNumber = i })
                            .ToList()
        };
        db.Tables.Add(table);
        db.SaveChanges();
        return table;
    }

    [Fact]
    public async Task GetTables_ReturnsOnlyOpenTables()
    {
        var db = BuildDbContext();
        SeedTable(db);
        var closed = SeedTable(db);
        closed.Status = TableStatus.Closed;
        db.SaveChanges();

        var controller = new LobbyController(db);
        var result     = await controller.GetTables(null, null, false) as Microsoft.AspNetCore.Mvc.OkObjectResult;

        var tables = (result!.Value as IEnumerable<object>)!.ToList();
        Assert.Single(tables); // only the open table
    }

    [Fact]
    public async Task GetTable_ReturnsNotFound_ForUnknownId()
    {
        var db         = BuildDbContext();
        var controller = new LobbyController(db);
        var result     = await controller.GetTable(Guid.NewGuid());

        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(result);
    }

    [Fact]
    public async Task GetTable_ReturnsTable_WhenExists()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db);

        var controller = new LobbyController(db);
        var result     = await controller.GetTable(table.Id) as Microsoft.AspNetCore.Mvc.OkObjectResult;

        Assert.NotNull(result);
        Assert.IsType<TableEntity>(result.Value);
    }

    [Fact]
    public async Task CreateTable_AddsTableWithCorrectSeats()
    {
        var db         = BuildDbContext();
        var controller = new LobbyController(db);

        var req = new CreateTableRequest("My Table", TableType.Ring, 25, 50, 2000, 10000, 6);
        var result = await controller.CreateTable(req) as Microsoft.AspNetCore.Mvc.CreatedAtActionResult;

        Assert.NotNull(result);
        var created = (TableEntity)result.Value!;
        Assert.Equal(6, created.Seats.Count);
        Assert.Equal(50L, created.BigBlind);
    }

    [Fact]
    public async Task TableSeats_AllStartEmpty()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db, maxSeats: 6);

        Assert.All(table.Seats, s => Assert.Null(s.PlayerId));
    }
}
