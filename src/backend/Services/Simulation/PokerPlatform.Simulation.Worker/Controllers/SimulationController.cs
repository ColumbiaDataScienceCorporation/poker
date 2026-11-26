using Microsoft.AspNetCore.Mvc;
using PokerPlatform.Domain.Enums;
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
            FullDayHours:    req.FullDayHours);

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
    public IActionResult Stop()
    {
        orchestrator.Stop();
        return Ok(new { Status = "stopped" });
    }

    [HttpGet("metrics")]
    public IActionResult GetMetrics() => Ok(orchestrator.GetMetrics());
}

public sealed record StartSimulationRequest(
    int    TableCount      = 10,
    int    BotsPerTable    = 6,
    double SpeedMultiplier = 1.0,
    SimulationMode Mode    = SimulationMode.SteadyState,
    bool   FullDayMode     = false,
    int    FullDayHours    = 24
);
