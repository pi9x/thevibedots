using StackExchange.Redis;

namespace CanvasApi.Shared;

/// <summary>
/// Background service that subscribes to the Redis "canvas:updates" channel
/// (published by canvas-projector) and fans the message out to all connected WebSocket clients.
/// </summary>
public class RedisPubSubListener : BackgroundService
{
    public const string Channel = "canvas:updates";

    private readonly IConnectionMultiplexer _redis;
    private readonly WebSocketConnectionManager _wsManager;
    private readonly ILogger<RedisPubSubListener> _logger;

    public RedisPubSubListener(
        IConnectionMultiplexer redis,
        WebSocketConnectionManager wsManager,
        ILogger<RedisPubSubListener> logger)
    {
        _redis = redis;
        _wsManager = wsManager;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var sub = _redis.GetSubscriber();

        await sub.SubscribeAsync(
            RedisChannel.Literal(Channel),
            async (_, message) =>
            {
                if (!message.HasValue) return;
                _logger.LogDebug("Fanning out canvas update to WebSocket clients");
                await _wsManager.BroadcastAsync(message!, stoppingToken);
            });

        _logger.LogInformation("Subscribed to Redis channel '{Channel}'", Channel);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }
}
