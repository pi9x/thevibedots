using System.Text.Json;
using CanvasApi.Shared;

namespace CanvasApi.Features.Pixels;

public static class PixelEndpoints
{
    public static void MapPixelEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/pixels", HandlePlacePixel)
           .WithName("PlacePixel")
           .AddOpenApiOperationTransformer((_, _, _) => Task.CompletedTask)
           .Produces<PlacePixelResponse>(StatusCodes.Status200OK)
           .ProducesProblem(StatusCodes.Status400BadRequest);

        app.MapGet("/api/v1/colors", HandleGenerateColors)
           .WithName("GenerateColors")
           .AddOpenApiOperationTransformer((_, _, _) => Task.CompletedTask)
           .Produces<ColorsResponse>(StatusCodes.Status200OK);
    }

    private static async Task<IResult> HandlePlacePixel(
        PlacePixelRequest request,
        HttpRequest httpRequest,
        CanvasStateService canvasState,
        EventStoreService eventStore,
        ILogger<Program> logger,
        CancellationToken ct)
    {
        var sessionId = httpRequest.Headers["X-Session-Id"].FirstOrDefault();
        if (string.IsNullOrEmpty(sessionId))
            return Results.Problem("Missing X-Session-Id header", statusCode: StatusCodes.Status400BadRequest);

        if (!IsValidHexColor(request.Color))
            return Results.Problem($"Invalid color '{request.Color}'. Expected #RRGGBB", statusCode: StatusCodes.Status400BadRequest);

        var username = await canvasState.GetUsernameAsync(sessionId);
        if (username is null)
            return Results.Problem("Session not found. Call POST /api/v1/sessions first.", statusCode: StatusCodes.Status400BadRequest);

        var pos = await canvasState.ClaimNextPositionAsync();

        var events = new List<object>
        {
            new PixelPlacedEvent(
                Guid.NewGuid().ToString("N"),
                sessionId,
                username,
                pos.X, pos.Y,
                request.Color,
                pos.CanvasSize,
                DateTimeOffset.UtcNow)
        };

        if (pos.CanvasGrew)
            events.Add(new CanvasSizeIncreasedEvent(pos.CanvasSize, pos.CanvasSize + 1, DateTimeOffset.UtcNow));

        await eventStore.AppendEventsAsync(events, ct);
        await canvasState.IncrementContributionAsync(sessionId);

        logger.LogInformation(
            "Pixel ({X},{Y}) color={Color} username={Username} canvasSize={Size}",
            pos.X, pos.Y, request.Color, username, pos.CanvasSize);

        return Results.Ok(new PlacePixelResponse(pos.X, pos.Y, pos.CanvasSize));
    }

    private static IResult HandleGenerateColors()
    {
        var colors = Enumerable.Range(0, 3)
            .Select(_ => $"#{Random.Shared.Next(0x1000000):X6}")
            .ToArray();
        return Results.Ok(new ColorsResponse(colors));
    }

    private static bool IsValidHexColor(string color) =>
        color.Length == 7
        && color[0] == '#'
        && color[1..].All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}

public record PlacePixelRequest(string Color);
public record PlacePixelResponse(int X, int Y, int CanvasSize);
public record ColorsResponse(string[] Colors);
