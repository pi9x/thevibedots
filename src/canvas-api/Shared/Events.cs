namespace CanvasApi.Shared;

public record PixelPlacedEvent(
    string EventId,
    string SessionId,
    string Username,
    int X,
    int Y,
    string Color,
    int CanvasSize,
    DateTimeOffset Timestamp);

public record CanvasSizeIncreasedEvent(
    int OldSize,
    int NewSize,
    DateTimeOffset Timestamp);

public record SessionStartedEvent(
    string SessionId,
    string Username,
    DateTimeOffset Timestamp);
