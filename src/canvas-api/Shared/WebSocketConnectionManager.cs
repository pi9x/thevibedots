using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace CanvasApi.Shared;

public class WebSocketConnectionManager
{
    private readonly ConcurrentDictionary<string, WebSocket> _sockets = new();
    private readonly ILogger<WebSocketConnectionManager> _logger;

    public WebSocketConnectionManager(ILogger<WebSocketConnectionManager> logger)
    {
        _logger = logger;
    }

    public string Register(WebSocket socket)
    {
        var id = Guid.NewGuid().ToString("N");
        _sockets[id] = socket;
        _logger.LogInformation("WebSocket {Id} connected — total: {Count}", id, _sockets.Count);
        return id;
    }

    public void Unregister(string id)
    {
        _sockets.TryRemove(id, out _);
        _logger.LogInformation("WebSocket {Id} disconnected — total: {Count}", id, _sockets.Count);
    }

    public async Task BroadcastAsync(string message, CancellationToken ct = default)
    {
        var payload = Encoding.UTF8.GetBytes(message);
        var stale = new List<string>();

        foreach (var (id, ws) in _sockets)
        {
            if (ws.State != WebSocketState.Open) { stale.Add(id); continue; }
            try
            {
                await ws.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Send to WebSocket {Id} failed", id);
                stale.Add(id);
            }
        }

        foreach (var id in stale) Unregister(id);
    }

    public async Task SendToAsync(string id, string message, CancellationToken ct = default)
    {
        if (!_sockets.TryGetValue(id, out var ws) || ws.State != WebSocketState.Open) return;
        var payload = Encoding.UTF8.GetBytes(message);
        await ws.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, ct);
    }
}
