using Microsoft.AspNetCore.Mvc;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.Simulation.Worker.Orchestration;

namespace PokerPlatform.Simulation.Worker.Controllers;

[ApiController]
[Route("api/simulation")]
public sealed class SimulationController(SimulationOrchestrator orchestrator) : ControllerBase
{
    [HttpPost("start")]
    public async Task<IActionResult> Start([FromBody] StartSimulationRequest req)
    {
        var config = new SimulationConfig(
            TableCount:      req.TableCount,
            BotsPerTable:    req.BotsPerTable,
            SpeedMultiplier: req.SpeedMultiplier,
            Mode:            req.Mode,
            FullDayMode:     req.FullDayMode,
            FullDayHours:    req.FullDayHours,
            PlayMode:        req.PlayMode);

        await orchestrator.StartAsync(config);
        double wallMinutes = req.FullDayMode ? req.FullDayHours * 60 / req.SpeedMultiplier : double.PositiveInfinity;
        return Ok(new
        {
            Status              = "started",
            Config              = config,
            EstimatedWallMinutes = req.FullDayMode ? wallMinutes : (double?)null
        });
    }

    [HttpPost("stop")]
    public async Task<IActionResult> Stop()
    {
        await orchestrator.StopAsync();
        return Ok(new { Status = "stopped" });
    }

    [HttpGet("metrics")]
    public IActionResult GetMetrics() => Ok(orchestrator.GetMetrics());

    // Human player sends an action for a simulation-managed table
    [HttpPost("tables/{tableId}/action")]
    public IActionResult PostAction(Guid tableId, [FromBody] SimHumanActionRequest req)
    {
        if (!Enum.TryParse<ActionType>(req.Action, ignoreCase: true, out var action))
            return BadRequest(new { error = "Unknown action." });
        var result = orchestrator.ApplyHumanAction(tableId, req.PlayerId, action, req.Amount);
        return result switch
        {
            GameEngine.Core.Engine.ActionResult.Ok          => Ok(new { status = "accepted" }),
            GameEngine.Core.Engine.ActionResult.NotYourTurn => Conflict(new { error = "Not your turn." }),
            _ => BadRequest(new { error = "Invalid action." })
        };
    }
    // Start bots for a practice table created by a user
    [HttpPost("tables/{tableId}/start-practice")]
    public async Task<IActionResult> StartPractice(Guid tableId,
        [FromQuery] long bigBlind = 20, [FromQuery] long buyIn = 400000, [FromQuery] int botCount = 2,
        [FromQuery] double speedMultiplier = 5.0)
    {
        await orchestrator.StartPracticeTableAsync(tableId, bigBlind, buyIn, botCount, speedMultiplier);
        return Ok(new { status = "practice started", tableId, botCount, speedMultiplier });
    }

    // Stop and remove a practice table's bots (called when the creator leaves)
    [HttpDelete("tables/{tableId}")]
    public IActionResult StopTable(Guid tableId)
    {
        orchestrator.StopTable(tableId);
        return Ok(new { status = "stopped", tableId });
    }

    // Remove a single player from a running table (lobby leave — triggers LeaveSeat mid-hand)
    [HttpDelete("tables/{tableId}/player/{playerId}")]
    public IActionResult RemovePlayer(Guid tableId, Guid playerId)
    {
        orchestrator.RemovePlayer(tableId, playerId);
        return Ok(new { status = "removed", tableId, playerId });
    }
}

public sealed record SimHumanActionRequest(Guid PlayerId, string Action, long Amount = 0);

public sealed record StartSimulationRequest(
    int    TableCount      = 10,
    int    BotsPerTable    = 6,
    double SpeedMultiplier = 1.0,
    SimulationMode Mode    = SimulationMode.SteadyState,
    bool   FullDayMode     = false,
    int    FullDayHours    = 24,
    bool   PlayMode        = false
);
