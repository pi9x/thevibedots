using StackExchange.Redis;

namespace CanvasApi.Shared;

/// <summary>
/// Manages canvas position state in Redis.
/// canvas:size        – current canvas edge length N
/// canvas:border_count – pixels filled in the current L-shaped border
///
/// Canvas growth strategy:
///   Each size-N canvas adds a right-column + bottom-row "L border" of (2N-1) new positions.
///   When the border is full the canvas grows to N+1 and a new border begins.
///   Old pixels are never cleared – they remain at their (x,y) coordinates.
///
/// Session keys:
///   session:{id}  HASH  username / contributions
/// </summary>
public class CanvasStateService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<CanvasStateService> _logger;

    // Lua: atomically claims the next pixel position.
    // Returns {x, y, canvas_size, resized (0|1)}
    private const string ClaimPositionLua = """
        local size  = tonumber(redis.call('GET', KEYS[1])) or 1
        local count = tonumber(redis.call('INCR', KEYS[2]))
        local idx   = count - 1

        -- Border for size N:
        --   positions 0 .. N-1     → right column (N-1, 0..N-1)
        --   positions N .. 2N-2    → bottom row   (0..N-2, N-1)
        local x, y
        if idx < size then
            x = size - 1
            y = idx
        else
            x = idx - size
            y = size - 1
        end

        local resized  = 0
        local max_border = 2 * size - 1
        if count >= max_border then
            redis.call('SET', KEYS[1], tostring(size + 1))
            redis.call('SET', KEYS[2], '0')
            resized = 1
        end

        return {x, y, size, resized}
        """;

    public CanvasStateService(IConnectionMultiplexer redis, ILogger<CanvasStateService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var sizeExists = await db.KeyExistsAsync("canvas:size");
        if (!sizeExists)
        {
            await db.StringSetAsync("canvas:size", "1");
            await db.StringSetAsync("canvas:border_count", "0");
            _logger.LogInformation("Canvas initialised at 1×1");
        }
    }

    public async Task<PixelPosition> ClaimNextPositionAsync()
    {
        var db = _redis.GetDatabase();
        var result = (RedisValue[]?)await db.ScriptEvaluateAsync(
            ClaimPositionLua,
            keys: [new RedisKey("canvas:size"), new RedisKey("canvas:border_count")])
            ?? throw new InvalidOperationException("Lua script returned null");

        return new PixelPosition(
            X: (int)result[0],
            Y: (int)result[1],
            CanvasSize: (int)result[2],
            CanvasGrew: (int)result[3] == 1);
    }

    public async Task<CanvasSnapshot> GetSnapshotAsync()
    {
        var db = _redis.GetDatabase();
        var size = (int?)await db.StringGetAsync("canvas:size") ?? 1;
        var entries = await db.HashGetAllAsync("canvas:pixels");
        var pixels = entries.ToDictionary(
            e => e.Name.ToString(),
            e => e.Value.ToString());
        return new CanvasSnapshot(size, pixels);
    }

    // ── Session ──────────────────────────────────────────────────────────────

    public async Task EnsureSessionAsync(string sessionId, string username)
    {
        var db = _redis.GetDatabase();
        var key = $"session:{sessionId}";
        await db.HashSetAsync(key, [new HashEntry("username", username)]);
        await db.KeyExpireAsync(key, TimeSpan.FromDays(30));
    }

    public async Task<string?> GetUsernameAsync(string sessionId)
    {
        var db = _redis.GetDatabase();
        var value = await db.HashGetAsync($"session:{sessionId}", "username");
        return value.HasValue ? value.ToString() : null;
    }

    public async Task IncrementContributionAsync(string sessionId)
    {
        var db = _redis.GetDatabase();
        await db.HashIncrementAsync($"session:{sessionId}", "contributions");
    }
}

public record PixelPosition(int X, int Y, int CanvasSize, bool CanvasGrew);

public record CanvasSnapshot(int Size, Dictionary<string, string> Pixels);
