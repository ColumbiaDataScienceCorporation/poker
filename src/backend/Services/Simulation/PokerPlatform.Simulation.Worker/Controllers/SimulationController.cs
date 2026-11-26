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
            Mode:            req.Mode);

        await orchestrator.StartAsync(config);
        return Ok(new { Status = "started", Config = config });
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
    int    TableCount     = 10,
    int    BotsPerTable   = 6,
    double SpeedMultiplier = 1.0,
    SimulationMode Mode   = SimulationMode.SteadyState
);
