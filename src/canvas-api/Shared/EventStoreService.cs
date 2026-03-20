using System.Text.Json;
using EventStore.Client;

namespace CanvasApi.Shared;

public class EventStoreService
{
    private readonly EventStoreClient _client;
    private readonly ILogger<EventStoreService> _logger;
    public const string CanvasStream = "canvas";

    public EventStoreService(EventStoreClient client, ILogger<EventStoreService> logger)
    {
        _client = client;
        _logger = logger;
    }

    public async Task AppendEventsAsync(IReadOnlyList<object> events, CancellationToken ct = default)
    {
        var esEvents = events.Select(e => new EventData(
            Uuid.NewUuid(),
            GetEventTypeName(e),
            JsonSerializer.SerializeToUtf8Bytes(e),
            contentType: "application/json"
        ));

        await _client.AppendToStreamAsync(
            CanvasStream,
            StreamState.Any,
            esEvents,
            cancellationToken: ct);

        _logger.LogInformation("Appended {Count} event(s) to stream '{Stream}'", events.Count, CanvasStream);
    }

    private static string GetEventTypeName(object e) => e switch
    {
        PixelPlacedEvent => "pixel.placed",
        CanvasSizeIncreasedEvent => "canvas.size.increased",
        SessionStartedEvent => "session.started",
        _ => e.GetType().Name
    };
}
