using Api;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

// Logs en JSON por stdout: Alloy los recoge y los manda a Loki.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

builder.Services.AddSingleton<ItemStore>();
builder.Services.AddHealthChecks();

var app = builder.Build();

var version = Environment.GetEnvironmentVariable("APP_VERSION") ?? "dev";

app.UseHttpMetrics();             // metricas http_request_* para Prometheus
app.MapHealthChecks("/healthz");  // probes de Kubernetes y pruebas de humo
app.MapMetrics();                 // GET /metrics

var api = app.MapGroup("/api");

api.MapGet("/version", () => new { version });

api.MapGet("/items", (ItemStore store) => store.GetAll());

api.MapGet("/items/{id:int}", (int id, ItemStore store) =>
    store.Get(id) is { } item ? Results.Ok(item) : Results.NotFound());

api.MapPost("/items", (CreateItem req, ItemStore store, ILogger<Program> log) =>
{
    try
    {
        var item = store.Add(req.Name);
        log.LogInformation("Item {ItemId} creado", item.Id);
        return Results.Created($"/api/items/{item.Id}", item);
    }
    catch (ArgumentException ex)
    {
        log.LogWarning("Item rechazado: {Reason}", ex.Message);
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = [ex.Message] });
    }
});

api.MapPatch("/items/{id:int}/toggle", (int id, ItemStore store) =>
    store.Toggle(id) is { } item ? Results.Ok(item) : Results.NotFound());

api.MapDelete("/items/{id:int}", (int id, ItemStore store) =>
    store.Remove(id) ? Results.NoContent() : Results.NotFound());

app.Logger.LogInformation("Backend {Version} iniciado", version);
app.Run();

// Necesario para WebApplicationFactory<Program> en las pruebas de integracion.
public partial class Program;
