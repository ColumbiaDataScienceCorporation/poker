using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using System.Text.Json;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.API.Hubs;
using PokerPlatform.GameEngine.API.Services;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;

namespace PokerPlatform.GameEngine.API.Controllers;

[ApiController]
[Route("api/games")]
[Authorize]
public sealed class GameController(TableOrchestrator orchestrator, IHubContext<TableHub> hub,
    TableStateCache stateCache) : ControllerBase
{
    private Guid CurrentUserId =>
        Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
            ?? throw new UnauthorizedAccessException());

    [HttpGet("{tableId}/current")]
    public IActionResult GetCurrentGame(Guid tableId)
    {
        var table = orchestrator.GetTable(tableId);
        if (table is null) return NotFound();
        return Ok(new { TableId = tableId, Status = table.Status, HandNumber = table.HandNumber });
    }

    [HttpPost("{tableId}/action")]
    public IActionResult PostAction(Guid tableId, [FromBody] ActionRequest req)
    {
        var table = orchestrator.GetTable(tableId);
        if (table is null) return NotFound(new { Error = "Table not found or no active hand." });

        var result = table.ApplyAction(CurrentUserId, req.ActionType, req.Amount);
        return result switch
        {
            Core.Engine.ActionResult.Ok            => Ok(new { Status = "accepted" }),
            Core.Engine.ActionResult.NotYourTurn   => Conflict(new { Error = "Not your turn." }),
            Core.Engine.ActionResult.InvalidAction => BadRequest(new { Error = "Invalid action." }),
            Core.Engine.ActionResult.TimedOut      => Conflict(new { Error = "Action timer expired." }),
            _                                      => StatusCode(500)
        };
    }

    // Receives serialised game events from the Simulation worker and broadcasts to table's SignalR group
    [AllowAnonymous]
    [HttpPost("internal/{tableId}/event")]
    public async Task<IActionResult> RelayEvent(Guid tableId, [FromQuery] string eventName, [FromBody] JsonElement payload)
    {
        stateCache.Update(tableId, eventName, payload);
        await hub.Clients.Group($"table:{tableId}").SendAsync(eventName, payload);
        return Ok();
    }

    // Sends a game event privately to a single user (e.g. hole cards)
    [AllowAnonymous]
    [HttpPost("internal/{tableId}/event/{playerId}")]
    public async Task<IActionResult> RelayPrivateEvent(Guid tableId, string playerId, [FromQuery] string eventName, [FromBody] JsonElement payload)
    {
        await hub.Clients.User(playerId).SendAsync(eventName, payload);
        return Ok();
    }
}

public sealed record ActionRequest(ActionType ActionType, long Amount = 0);
