using Serilog;
using PokerPlatform.Simulation.Worker.Orchestration;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog((ctx, cfg) => cfg.ReadFrom.Configuration(ctx.Configuration).WriteTo.Console());
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient();          // IHttpClientFactory for LobbyBridge
builder.Services.AddSingleton<LobbyBridge>();
builder.Services.AddSingleton<SimulationOrchestrator>();

var app = builder.Build();
app.UseSerilogRequestLogging();
app.MapControllers();
app.MapHealthChecks("/health/live");
app.MapHealthChecks("/health/ready");
app.Run();
