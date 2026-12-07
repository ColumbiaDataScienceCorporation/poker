using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.Json;
using PokerPlatform.Domain.Enums;
using PokerPlatform.Lobby.API.Data;

namespace PokerPlatform.Lobby.API.Controllers;

[ApiController]
[Route("api/lobby")]
public sealed class LobbyController(LobbyDbContext db, IHttpClientFactory http,
    IConfiguration config) : ControllerBase
{
    [HttpGet("tables")]
    public async Task<IActionResult> GetTables(
        [FromQuery] TableType? type,
        [FromQuery] string?    stakes,
        [FromQuery] bool       availableOnly = false)
    {
        var query = db.Tables.Include(t => t.Seats).AsQueryable();
        if (type.HasValue)       query = query.Where(t => t.TableType == type.Value);
        if (availableOnly)       query = query.Where(t => t.Seats.Any(s => s.PlayerId == null));
        query = query.Where(t => t.Status != TableStatus.Closed);

        var tables = await query.OrderBy(t => t.BigBlind).Take(100).ToListAsync();
        return Ok(tables.Select(t => new
        {
            t.Id, t.Name, t.GameType, t.TableType,
            t.SmallBlind, t.BigBlind, t.MinBuyIn, t.MaxBuyIn,
            t.MaxSeats, t.Status,
            PlayerCount  = t.Seats.Count(s => s.PlayerId.HasValue),
            SeatsAvailable = t.Seats.Count(s => !s.PlayerId.HasValue)
        }));
    }

    [HttpGet("tables/{id}")]
    public async Task<IActionResult> GetTable(Guid id)
    {
        var table = await db.Tables.Include(t => t.Seats).FirstOrDefaultAsync(t => t.Id == id);
        return table is null ? NotFound() : Ok(table);
    }

    [HttpPost("tables/{id}/join")]
    [Authorize]
    public async Task<IActionResult> JoinTable(Guid id, [FromBody] JoinTableRequest req)
    {
        var table = await db.Tables.Include(t => t.Seats).FirstOrDefaultAsync(t => t.Id == id);
        if (table is null) return NotFound();

        var playerId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        if (table.Seats.Any(s => s.PlayerId == playerId))
            return Conflict(new { Error = "Already seated at this table." });

        if (req.BuyIn < table.MinBuyIn)
            return BadRequest(new { Error = $"Minimum buy-in is ${table.MinBuyIn / 100m:F2}." });
        if (req.BuyIn > table.MaxBuyIn)
            return BadRequest(new { Error = $"Maximum buy-in is ${table.MaxBuyIn / 100m:F2}." });

        var freeSeat = req.SeatNumber.HasValue
            ? table.Seats.FirstOrDefault(s => s.SeatNumber == req.SeatNumber && s.PlayerId == null)
            : table.Seats.FirstOrDefault(s => s.PlayerId == null);

        if (freeSeat is null) return Conflict(new { Error = "No seats available." });

        freeSeat.PlayerId    = playerId;
        freeSeat.DisplayName = req.DisplayName;
        freeSeat.Stack       = req.BuyIn;
        await db.SaveChangesAsync();

        // Notify game engine so all table clients see the new seat immediately
        _ = NotifyPlayerJoinedAsync(id, freeSeat.SeatNumber, playerId, req.DisplayName, req.BuyIn);

        // Start a game machine for non-practice tables when 2+ humans are seated and no simulation is running yet
        int occupiedCount = table.Seats.Count(s => s.PlayerId != null);
        if (occupiedCount >= 2 && table.TableType != PokerPlatform.Domain.Enums.TableType.Practice)
        {
            var simUrl = config["ServiceUrls:Simulation"] ?? "http://localhost:5006";
            long buyin = table.MaxBuyIn > 0 ? table.MaxBuyIn : table.BigBlind * 100;
            _ = http.CreateClient().PostAsync(
                $"{simUrl}/api/simulation/tables/{table.Id}/start-practice?bigBlind={table.BigBlind}&buyIn={buyin}&botCount=0",
                null);
        }

        return Ok(new { SeatNumber = freeSeat.SeatNumber });
    }

    [HttpPost("tables/{id}/leave")]
    [Authorize]
    public async Task<IActionResult> LeaveTable(Guid id)
    {
        var playerId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var table = await db.Tables.Include(t => t.Seats).FirstOrDefaultAsync(t => t.Id == id);
        if (table is null) return NotFound();

        var seat = table.Seats.FirstOrDefault(s => s.PlayerId == playerId);
        if (seat is null) return NotFound();

        seat.PlayerId    = null;
        seat.DisplayName = null;
        seat.Stack       = 0;
        await db.SaveChangesAsync();

        // Always notify game engine so the seat clears on all clients immediately
        _ = NotifyPlayerLeftAsync(id, seat.SeatNumber);

        // Notify simulation to call LeaveSeat (handles mid-hand sitting-out)
        var simUrl2 = config["ServiceUrls:Simulation"] ?? "http://localhost:5006";
        _ = http.CreateClient().DeleteAsync($"{simUrl2}/api/simulation/tables/{id}/player/{playerId}");

        // Delete practice tables when the leaving player was the last human
        if (table.TableType == PokerPlatform.Domain.Enums.TableType.Practice)
        {
            bool anyHumansLeft = table.Seats.Any(s => s.PlayerId.HasValue && s.PlayerId != playerId);
            if (!anyHumansLeft)
            {
                db.Tables.Remove(table);
                await db.SaveChangesAsync();
                // Signal simulation to stop bots for this table
                var simUrl = config["ServiceUrls:Simulation"] ?? "http://localhost:5006";
                _ = http.CreateClient().DeleteAsync($"{simUrl}/api/simulation/tables/{id}");
            }
        }

        return Ok();
    }

    [HttpPost("tables")]
    [Authorize]
    public async Task<IActionResult> CreateTable([FromBody] CreateTableRequest req)
    {
        var table = new TableEntity
        {
            Name       = req.Name,
            TableType  = req.TableType,
            SmallBlind = req.SmallBlind,
            BigBlind   = req.BigBlind,
            MinBuyIn   = req.MinBuyIn,
            MaxBuyIn   = req.MaxBuyIn,
            MaxSeats   = req.MaxSeats,
            Seats      = Enumerable.Range(1, req.MaxSeats)
                            .Select(i => new TableSeatEntity { SeatNumber = i })
                            .ToList()
        };
        db.Tables.Add(table);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetTable), new { id = table.Id }, table);
    }

    // Creates a practice table, auto-seats the creator, and signals the simulation to spawn bots
    [HttpPost("practice/create")]
    [Authorize]
    public async Task<IActionResult> CreatePracticeTable([FromBody] CreatePracticeRequest req)
    {
        var playerId    = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);
        var displayName = User.FindFirst("display_name")?.Value ?? "Player";
        long bb   = req.BigBlind;
        long sb   = bb / 2;
        long buyin = bb * 100 * 100; // 100 BB default
        int bots  = Math.Clamp(req.BotCount, 1, 4);
        int seats = bots + 3; // room for bots + up to 3 humans

        var table = new TableEntity
        {
            Name       = $"Practice — {displayName}",
            TableType  = PokerPlatform.Domain.Enums.TableType.Practice,
            SmallBlind = sb, BigBlind = bb,
            MinBuyIn   = bb * 20 * 100, MaxBuyIn = buyin,
            MaxSeats   = seats,
            Seats      = Enumerable.Range(1, seats).Select(i => new TableSeatEntity { SeatNumber = i }).ToList()
        };
        db.Tables.Add(table);
        // Auto-seat the creator in seat 1
        var creatorSeat = table.Seats.First();
        creatorSeat.PlayerId    = playerId;
        creatorSeat.DisplayName = displayName;
        creatorSeat.Stack       = buyin;
        await db.SaveChangesAsync();

        // Signal simulation to start bots for this practice table
        var simUrl = config["ServiceUrls:Simulation"] ?? "http://localhost:5006";
        _ = http.CreateClient().PostAsync(
            $"{simUrl}/api/simulation/tables/{table.Id}/start-practice?bigBlind={bb}&buyIn={buyin}&botCount={bots}&speedMultiplier={req.SpeedMultiplier}",
            null);

        return Ok(new { TableId = table.Id, SeatNumber = creatorSeat.SeatNumber, Name = table.Name });
    }

    // Clears all occupied seats on Ring tables — called by simulation on stop so stale bots don't block next start
    [AllowAnonymous]
    [HttpDelete("internal/bot-seats")]
    public async Task<IActionResult> ClearBotSeats()
    {
        var ringSeats = await db.Tables
            .Where(t => t.TableType == TableType.Ring)
            .Include(t => t.Seats)
            .SelectMany(t => t.Seats)
            .Where(s => s.PlayerId != null)
            .ToListAsync();

        // Await all PlayerLeft notifications so they reach the game engine before the response returns
        await Task.WhenAll(ringSeats.Select(seat => NotifyPlayerLeftAsync(seat.TableId, seat.SeatNumber)));

        foreach (var seat in ringSeats)
        {
            seat.PlayerId    = null;
            seat.DisplayName = null;
            seat.Stack       = 0;
        }
        await db.SaveChangesAsync();
        return Ok(new { cleared = ringSeats.Count });
    }

    private async Task NotifyPlayerLeftAsync(Guid tableId, int seatNumber)
    {
        var gameEngineUrl = config["ServiceUrls:GameEngine"] ?? "http://localhost:5002";
        var payload = JsonSerializer.Serialize(new { seatNumber });
        try
        {
            await http.CreateClient().PostAsync(
                $"{gameEngineUrl}/api/games/internal/{tableId}/event?eventName=PlayerLeft",
                new StringContent(payload, Encoding.UTF8, "application/json"));
        }
        catch { /* best-effort */ }
    }

    private async Task NotifyPlayerJoinedAsync(Guid tableId, int seatNumber, Guid playerId, string displayName, long stack)
    {
        var gameEngineUrl = config["ServiceUrls:GameEngine"] ?? "http://localhost:5002";
        var payload = JsonSerializer.Serialize(new { seatNumber, playerId, displayName, stack });
        try
        {
            await http.CreateClient().PostAsync(
                $"{gameEngineUrl}/api/games/internal/{tableId}/event?eventName=PlayerJoined",
                new StringContent(payload, Encoding.UTF8, "application/json"));
        }
        catch { /* best-effort; frontend already updated its own store */ }
    }
}

public sealed record JoinTableRequest(long BuyIn, string DisplayName, int? SeatNumber = null);
public sealed record CreateTableRequest(
    string Name, TableType TableType,
    long SmallBlind, long BigBlind, long MinBuyIn, long MaxBuyIn, int MaxSeats = 9);
public sealed record CreatePracticeRequest(long BigBlind = 20, int BotCount = 2, double SpeedMultiplier = 5.0);
