using CanvasApi.Features.Canvas;
using CanvasApi.Features.Pixels;
using CanvasApi.Features.Sessions;
using CanvasApi.Shared;
using EventStore.Client;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

// ── EventStoreDB ─────────────────────────────────────────────────────────────
var esConnStr = builder.Configuration["EventStore:ConnectionString"]
    ?? "esdb://localhost:2113?tls=false";
builder.Services.AddSingleton(new EventStoreClient(EventStoreClientSettings.Create(esConnStr)));
builder.Services.AddSingleton<EventStoreService>();

// ── Redis ─────────────────────────────────────────────────────────────────────
var redisConnStr = builder.Configuration["Redis:ConnectionString"] ?? "localhost:6379";
builder.Services.AddSingleton<IConnectionMultiplexer>(
    ConnectionMultiplexer.Connect(redisConnStr));
builder.Services.AddSingleton<CanvasStateService>();

// ── WebSocket ─────────────────────────────────────────────────────────────────
builder.Services.AddSingleton<WebSocketConnectionManager>();
builder.Services.AddHostedService<RedisPubSubListener>();

builder.Services.AddOpenApi();

var app = builder.Build();

// ── Middleware ────────────────────────────────────────────────────────────────
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapOpenApi();

// ── Initialise canvas state ───────────────────────────────────────────────────
var canvasState = app.Services.GetRequiredService<CanvasStateService>();
await canvasState.InitializeAsync();

// ── Routes ────────────────────────────────────────────────────────────────────
app.MapSessionEndpoints();
app.MapPixelEndpoints();
app.MapCanvasEndpoints();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Logger.LogInformation("Canvas API started");
app.Run();

// Make the implicit Program class visible to integration tests
public partial class Program { }
