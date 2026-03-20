using CanvasApi.Shared;

namespace CanvasApi.Features.Sessions;

public static class SessionEndpoints
{
    private static readonly string[] Adjectives =
    [
        "Swift", "Bold", "Bright", "Calm", "Daring", "Epic", "Fierce", "Gentle",
        "Happy", "Jolly", "Kind", "Lively", "Mighty", "Noble", "Quick", "Radiant",
        "Silent", "Tactful", "Unique", "Vivid", "Wild", "Zesty"
    ];

    private static readonly string[] Animals =
    [
        "Panda", "Tiger", "Eagle", "Dolphin", "Fox", "Wolf", "Bear", "Hawk",
        "Lion", "Raven", "Shark", "Lynx", "Otter", "Bison", "Crane", "Gecko"
    ];

    public static void MapSessionEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/sessions", HandleGetOrCreate)
           .WithName("GetOrCreateSession")
           .AddOpenApiOperationTransformer((_, _, _) => Task.CompletedTask)
           .Produces<SessionResponse>(StatusCodes.Status200OK);
    }

    private static async Task<IResult> HandleGetOrCreate(
        HttpRequest request,
        CanvasStateService canvasState,
        EventStoreService eventStore,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        var sessionId = request.Headers["X-Session-Id"].FirstOrDefault()
            ?? Guid.NewGuid().ToString("N");

        var existing = await canvasState.GetUsernameAsync(sessionId);
        if (existing is not null)
            return Results.Ok(new SessionResponse(sessionId, existing));

        var username = $"{Adjectives[Random.Shared.Next(Adjectives.Length)]}{Animals[Random.Shared.Next(Animals.Length)]}";

        await canvasState.EnsureSessionAsync(sessionId, username);

        await eventStore.AppendEventsAsync(
            [new SessionStartedEvent(sessionId, username, DateTimeOffset.UtcNow)],
            ct);

        logger.LogInformation("Session created: {SessionId} → {Username}", sessionId, username);
        return Results.Ok(new SessionResponse(sessionId, username));
    }
}

public record SessionResponse(string SessionId, string Username);
