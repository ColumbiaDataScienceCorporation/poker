using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Lobby.API.Controllers;
using PokerPlatform.Lobby.API.Data;
using System.Security.Claims;

namespace PokerPlatform.Lobby.Tests;

public class LobbyControllerTests
{
    private static LobbyDbContext BuildDbContext() =>
        new(new DbContextOptionsBuilder<LobbyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static LobbyController BuildController(LobbyDbContext db, Guid? userId = null)
    {
        var mockHttp   = Mock.Of<System.Net.Http.IHttpClientFactory>();
        var mockConfig = new ConfigurationBuilder().Build();
        var ctrl       = new LobbyController(db, mockHttp, mockConfig);
        var id         = userId ?? Guid.NewGuid();
        ctrl.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                [
                    new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                    new Claim("display_name", "TestPlayer")
                ], "test"))
            }
        };
        return ctrl;
    }

    private static TableEntity SeedTable(LobbyDbContext db, int maxSeats = 9,
        long minBuyIn = 5000, long maxBuyIn = 20000)
    {
        var table = new TableEntity
        {
            Name       = "Test Table",
            TableType  = TableType.Ring,
            SmallBlind = 50,
            BigBlind   = 100,
            MinBuyIn   = minBuyIn,
            MaxBuyIn   = maxBuyIn,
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
        var db     = BuildDbContext();
        SeedTable(db);
        var closed = SeedTable(db);
        closed.Status = TableStatus.Closed;
        db.SaveChanges();

        var ctrl   = BuildController(db);
        var result = await ctrl.GetTables(null, null, false) as OkObjectResult;

        var tables = (result!.Value as IEnumerable<object>)!.ToList();
        Assert.Single(tables);
    }

    [Fact]
    public async Task GetTable_ReturnsNotFound_ForUnknownId()
    {
        var ctrl   = BuildController(BuildDbContext());
        var result = await ctrl.GetTable(Guid.NewGuid());
        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetTable_ReturnsTable_WhenExists()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db);
        var ctrl  = BuildController(db);
        var result = await ctrl.GetTable(table.Id) as OkObjectResult;
        Assert.NotNull(result);
        Assert.IsType<TableEntity>(result.Value);
    }

    [Fact]
    public async Task CreateTable_AddsTableWithCorrectSeats()
    {
        var db   = BuildDbContext();
        var ctrl = BuildController(db);
        var req  = new CreateTableRequest("My Table", TableType.Ring, 25, 50, 2000, 10000, 6);
        var result = await ctrl.CreateTable(req) as CreatedAtActionResult;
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

    // ── Buy-in validation ──────────────────────────────────────────────────

    [Fact]
    public async Task JoinTable_BuyInBelowMinimum_ReturnsBadRequest()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db, minBuyIn: 5000, maxBuyIn: 20000);
        var ctrl  = BuildController(db);

        var result = await ctrl.JoinTable(table.Id, new JoinTableRequest(BuyIn: 4999, DisplayName: "X"));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task JoinTable_BuyInAboveMaximum_ReturnsBadRequest()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db, minBuyIn: 5000, maxBuyIn: 20000);
        var ctrl  = BuildController(db);

        var result = await ctrl.JoinTable(table.Id, new JoinTableRequest(BuyIn: 20001, DisplayName: "X"));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task JoinTable_BuyInAtMinimum_Succeeds()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db, minBuyIn: 5000, maxBuyIn: 20000);
        var ctrl  = BuildController(db);

        var result = await ctrl.JoinTable(table.Id, new JoinTableRequest(BuyIn: 5000, DisplayName: "X"));

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task JoinTable_BuyInAtMaximum_Succeeds()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db, minBuyIn: 5000, maxBuyIn: 20000);
        var ctrl  = BuildController(db);

        var result = await ctrl.JoinTable(table.Id, new JoinTableRequest(BuyIn: 20000, DisplayName: "X"));

        Assert.IsType<OkObjectResult>(result);
    }

    [Fact]
    public async Task JoinTable_AlreadySeated_ReturnsConflict()
    {
        var db     = BuildDbContext();
        var table  = SeedTable(db);
        var userId = Guid.NewGuid();
        var ctrl   = BuildController(db, userId);

        await ctrl.JoinTable(table.Id, new JoinTableRequest(BuyIn: 10000, DisplayName: "P"));
        var second = await ctrl.JoinTable(table.Id, new JoinTableRequest(BuyIn: 10000, DisplayName: "P"));

        Assert.IsType<ConflictObjectResult>(second);
    }

    [Fact]
    public async Task JoinTable_NoSeatsAvailable_ReturnsConflict()
    {
        var db    = BuildDbContext();
        var table = SeedTable(db, maxSeats: 1, minBuyIn: 100, maxBuyIn: 50000);
        var ctrl1 = BuildController(db, Guid.NewGuid());
        await ctrl1.JoinTable(table.Id, new JoinTableRequest(BuyIn: 1000, DisplayName: "P1"));

        var ctrl2  = BuildController(db, Guid.NewGuid());
        var result = await ctrl2.JoinTable(table.Id, new JoinTableRequest(BuyIn: 1000, DisplayName: "P2"));

        Assert.IsType<ConflictObjectResult>(result);
    }
}
