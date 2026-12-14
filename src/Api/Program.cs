using Api;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Prometheus;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// Logs en JSON por stdout: Alloy los recoge y los manda a Loki.
builder.Logging.ClearProviders();
builder.Logging.AddJsonConsole();

var health = builder.Services.AddHealthChecks();

// Con REDIS_CONNECTION (cluster) todas las replicas comparten datos en Redis.
// Sin ella (pruebas, local) se usa el almacen en memoria.
var redisConnection = builder.Configuration["REDIS_CONNECTION"];
if (string.IsNullOrWhiteSpace(redisConnection))
{
    builder.Services.AddSingleton<IItemStore, ItemStore>();
}
else
{
    var options = ConfigurationOptions.Parse(redisConnection);
    options.AbortOnConnectFail = false; // arranca aunque Redis aun no este listo; reintenta solo
    var mux = ConnectionMultiplexer.Connect(options);
    builder.Services.AddSingleton<IConnectionMultiplexer>(mux);
    builder.Services.AddSingleton<IItemStore, RedisItemStore>();
    health.AddCheck("redis",
        () => mux.IsConnected ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Sin conexion a Redis"),
        tags: ["ready"]);
}

var app = builder.Build();

var version = Environment.GetEnvironmentVariable("APP_VERSION") ?? "dev";
var pod = Environment.MachineName; // en Kubernetes, el nombre del pod

// Cabecera con el pod que atendio la peticion: permite ver el balanceo de carga.
app.Use((ctx, next) =>
{
    ctx.Response.Headers["X-Served-By"] = pod;
    return next(ctx);
});

app.UseHttpMetrics();             // metricas http_request_* para Prometheus
// Liveness: el proceso responde (sin dependencias, para no reiniciar pods si cae Redis).
app.MapHealthChecks("/healthz", new() { Predicate = _ => false });
// Readiness: ademas, Redis accesible. Si no, el pod sale del balanceo.
app.MapHealthChecks("/readyz", new() { Predicate = c => c.Tags.Contains("ready") });
app.MapMetrics();                 // GET /metrics

var api = app.MapGroup("/api");

api.MapGet("/version", () => new { version, pod });

api.MapGet("/items", (IItemStore store) => store.GetAll());

api.MapGet("/items/{id:int}", (int id, IItemStore store) =>
    store.Get(id) is { } item ? Results.Ok(item) : Results.NotFound());

api.MapPost("/items", (CreateItem req, IItemStore store, ILogger<Program> log) =>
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

api.MapPatch("/items/{id:int}/toggle", (int id, IItemStore store) =>
    store.Toggle(id) is { } item ? Results.Ok(item) : Results.NotFound());

api.MapDelete("/items/{id:int}", (int id, IItemStore store) =>
    store.Remove(id) ? Results.NoContent() : Results.NotFound());

app.Logger.LogInformation("Backend {Version} iniciado en {Pod} (almacen: {Store})",
    version, pod, string.IsNullOrWhiteSpace(redisConnection) ? "memoria" : "redis");
app.Run();

// Necesario para WebApplicationFactory<Program> en las pruebas de integracion.
public partial class Program;
