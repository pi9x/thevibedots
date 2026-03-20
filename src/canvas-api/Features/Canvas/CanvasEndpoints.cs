using System.Net.WebSockets;
using System.Text.Json;
using CanvasApi.Shared;

namespace CanvasApi.Features.Canvas;

public static class CanvasEndpoints
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static void MapCanvasEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/canvas", HandleGetCanvas)
            .WithName("GetCanvas")
            .AddOpenApiOperationTransformer((_, _, _) => Task.CompletedTask)
            .Produces<CanvasResponse>(StatusCodes.Status200OK);

        // WebSocket upgrade — not a conventional HTTP endpoint
        app.Map("/ws", HandleWebSocket);
    }

    private static async Task<IResult> HandleGetCanvas(
        CanvasStateService canvasState,
        CancellationToken ct)
    {
        var snap = await canvasState.GetSnapshotAsync();
        return Results.Ok(new CanvasResponse(snap.Size, snap.Pixels));
    }

    private static async Task HandleWebSocket(
        HttpContext ctx,
        CanvasStateService canvasState,
        WebSocketConnectionManager wsManager,
        ILogger<Program> logger)
    {
        if (!ctx.WebSockets.IsWebSocketRequest)
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var sessionId = ctx.Request.Query["sessionId"].FirstOrDefault() ?? "";
        var username = await canvasState.GetUsernameAsync(sessionId) ?? "Unknown";

        using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
        var wsId = wsManager.Register(ws);

        // Send the full canvas snapshot so the new client can paint immediately
        var snap = await canvasState.GetSnapshotAsync();
        var initMsg = JsonSerializer.Serialize(new
        {
            type = "init",
            data = new
            {
                size = snap.Size,
                pixels = snap.Pixels,
                username,
                sessionId
            }
        }, JsonOpts);
        await wsManager.SendToAsync(wsId, initMsg, ctx.RequestAborted);

        // Hold the connection open; messages from client are ignored (read-only protocol)
        var buffer = new byte[256];
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var result = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
                if (result.MessageType == WebSocketMessageType.Close) break;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            wsManager.Unregister(wsId);
        }
    }
}

public record CanvasResponse(int Size, Dictionary<string, string> Pixels);
